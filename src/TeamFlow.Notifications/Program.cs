using Microsoft.AspNetCore.Server.Kestrel.Core;
using TeamFlow.Notifications.Services;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options =>
    options.ConfigureEndpointDefaults(endpoint => endpoint.Protocols = HttpProtocols.Http2));

var grpcApiKey = builder.Configuration["Grpc:ApiKey"];
if (string.IsNullOrWhiteSpace(grpcApiKey) || grpcApiKey.Length < 32)
    throw new InvalidOperationException("Grpc:ApiKey must contain at least 32 characters.");

builder.Services.AddOptions<SmtpOptions>()
    .Bind(builder.Configuration.GetSection(SmtpOptions.SectionName))
    .Validate(options => !string.IsNullOrWhiteSpace(options.Host), "Smtp:Host is required.")
    .Validate(options => options.Port is >= 1 and <= 65535, "Smtp:Port must be between 1 and 65535.")
    .Validate(options => !string.IsNullOrWhiteSpace(options.From), "Smtp:From is required.")
    .Validate(options => options.TimeoutSeconds is >= 1 and <= 120, "Smtp:TimeoutSeconds must be between 1 and 120.")
    .ValidateOnStart();
builder.Services.AddSingleton<ISmtpEmailSender, SmtpEmailSender>();
builder.Services.AddGrpc(options => options.Interceptors.Add<EmailApiKeyInterceptor>());

var app = builder.Build();

app.MapGrpcService<EmailDeliveryService>();
app.MapGet("/health/live", () => Results.Ok(new { status = "healthy" }));
app.MapGet("/", () => "TeamFlow notification service. Use the authenticated gRPC EmailService endpoint.");

app.Run();
