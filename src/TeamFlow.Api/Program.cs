using System.Threading.RateLimiting;
using FluentValidation;
using HealthChecks.NpgSql;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Serilog;
using System.Text;
using System.Text.Json.Serialization;
using TeamFlow.Api.Authentication;
using TeamFlow.Api.Background;
using TeamFlow.Api.Notifications;
using TeamFlow.Api.Realtime;
using TeamFlow.Api.Security;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Application.Features.Workspaces;
using TeamFlow.Contracts;
using TeamFlow.Infrastructure.Exports;
using TeamFlow.Infrastructure.Identity;
using TeamFlow.Infrastructure.Notifications;
using TeamFlow.Infrastructure.Persistence;
using TeamFlow.Infrastructure.Storage;
using TeamFlow.Infrastructure.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, configuration) =>
{
    configuration.ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .WriteTo.Console();
    var seqUrl = context.Configuration["Serilog:SeqUrl"];
    if (!string.IsNullOrWhiteSpace(seqUrl))
        configuration.WriteTo.Seq(seqUrl);
});

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwtOptions.SigningKey) || Encoding.UTF8.GetByteCount(jwtOptions.SigningKey) < 32)
    throw new InvalidOperationException("Jwt:SigningKey must contain at least 32 bytes.");

builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<IAppDbContext>(services => services.GetRequiredService<TeamFlowDbContext>());
builder.Services.AddScoped<IMembershipService, MembershipService>();
builder.Services.AddScoped<IUserDirectory, UserDirectory>();
builder.Services.AddScoped<AuthCookieService>();
builder.Services.AddSingleton<JwtTokenService>();

var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("TeamFlow");
if ((builder.Configuration["DataProtection:Provider"] ?? "FileSystem").Equals("Postgres", StringComparison.OrdinalIgnoreCase))
    dataProtection.PersistKeysToDbContext<TeamFlowDbContext>();
else
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(Path.IsPathRooted(builder.Configuration["DataProtection:KeysDirectory"] ?? "App_Data/dp-keys")
        ? builder.Configuration["DataProtection:KeysDirectory"]!
        : Path.Combine(builder.Environment.ContentRootPath, builder.Configuration["DataProtection:KeysDirectory"] ?? "App_Data/dp-keys")));

builder.Services.AddDbContext<TeamFlowDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddIdentity<AppUser, IdentityRole<Guid>>()
    .AddEntityFrameworkStores<TeamFlowDbContext>()
    .AddDefaultTokenProviders();
builder.Services.Configure<IdentityOptions>(options =>
{
    options.Password.RequiredLength = 12;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireDigit = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.User.RequireUniqueEmail = true;
    options.SignIn.RequireConfirmedEmail = false;
});
builder.Services.AddOptions<JwtOptions>()
    .Bind(jwtSection)
    .Validate(options => !string.IsNullOrWhiteSpace(options.Issuer), "Jwt:Issuer is required.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.Audience), "Jwt:Audience is required.")
    .Validate(options => Encoding.UTF8.GetByteCount(options.SigningKey) >= 32, "Jwt:SigningKey must contain at least 32 bytes.")
    .Validate(options => options.AccessTokenMinutes is >= 1 and <= 1440, "Jwt:AccessTokenMinutes must be between 1 and 1440.")
    .Validate(options => options.RefreshTokenDays is >= 1 and <= 30, "Jwt:RefreshTokenDays must be between 1 and 30.")
    .ValidateOnStart();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(bearerOptions =>
    {
        bearerOptions.MapInboundClaims = false;
        bearerOptions.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        bearerOptions.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (context.HttpContext.Request.Path.StartsWithSegments("/hubs/board"))
                {
                    var accessToken = context.Request.Query["access_token"];
                    if (!string.IsNullOrWhiteSpace(accessToken))
                        context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnAuthenticationFailed = context =>
            {
                var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
                logger.LogDebug("JWT authentication failed: {Reason}", context.Exception.Message);
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("auth", limiter =>
    {
        limiter.PermitLimit = 5;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy("teamflow-web", policy => policy
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

builder.Services.AddMediatR(configuration =>
{
    configuration.RegisterServicesFromAssembly(typeof(CreateWorkspaceCommand).Assembly);
    configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));
});
builder.Services.AddValidatorsFromAssemblyContaining<CreateWorkspaceCommandValidator>();
builder.Services.AddSignalR();
builder.Services.AddScoped<INotificationService, SignalRNotificationService>();
builder.Services.AddScoped<IExportProcessor, ExportProcessor>();
builder.Services.AddScoped<IEmailQueue, EmailQueue>();
builder.Services.AddNotificationGrpcClient(builder.Configuration);
builder.Services.AddHostedService<OutboxEmailWorker>();
builder.Services.AddSingleton<BackgroundTaskQueue>();
builder.Services.AddSingleton<IBackgroundTaskQueue>(services => services.GetRequiredService<BackgroundTaskQueue>());
builder.Services.AddHostedService<QueuedHostedService>();

var storageProvider = builder.Configuration["FileStorage:Provider"] ?? "Local";
if (storageProvider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddScoped<IFileStorage, PostgresFileStorage>();
}
else
{
    IFileStorage fileStorage = storageProvider.Equals("AzureBlob", StringComparison.OrdinalIgnoreCase)
        ? new AzureBlobFileStorage(
            builder.Configuration["FileStorage:ConnectionString"] ?? string.Empty,
            builder.Configuration["FileStorage:ContainerName"] ?? "teamflow-private")
        : storageProvider.Equals("Local", StringComparison.OrdinalIgnoreCase)
            ? new LocalFileStorage(Path.IsPathRooted(builder.Configuration["FileStorage:RootPath"] ?? "App_Data/uploads")
                ? builder.Configuration["FileStorage:RootPath"]!
                : Path.Combine(builder.Environment.ContentRootPath, builder.Configuration["FileStorage:RootPath"] ?? "App_Data/uploads"))
            : throw new InvalidOperationException("FileStorage:Provider must be Local, Postgres, or AzureBlob.");
    builder.Services.AddSingleton(fileStorage);
}

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Short-lived access token. Do not store it in browser localStorage."
        };
        document.Components.SecuritySchemes["RefreshCookie"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Cookie,
            Name = AuthCookieService.RefreshCookieName,
            Description = "HttpOnly refresh cookie used only by refresh and logout endpoints."
        };
        return Task.CompletedTask;
    });
});
builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "postgres", tags: ["ready"]);

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();
var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedHeaders.KnownIPNetworks.Clear();
forwardedHeaders.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeaders);
app.UseHttpsRedirection();
app.UseCors("teamflow-web");
app.UseRateLimiter();
app.UseAuthentication();
app.UseRouting();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapControllers();
app.MapHub<BoardHub>("/hubs/board");
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

if (app.Configuration.GetValue("Database:AutoMigrate", true))
{
    using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
    await db.Database.MigrateAsync();
}
if (app.Environment.IsDevelopment())
{
    using var seedScope = app.Services.CreateAsyncScope();
    await SeedData.InitializeAsync(seedScope.ServiceProvider);
}

app.Run();

public partial class Program;
