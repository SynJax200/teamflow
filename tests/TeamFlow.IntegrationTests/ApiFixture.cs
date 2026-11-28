using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Identity;
using TeamFlow.Api.Authentication;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Identity;
using TeamFlow.Infrastructure.Notifications;
using TeamFlow.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace TeamFlow.IntegrationTests;

[CollectionDefinition("API integration")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;

public sealed class ApiFixture : IAsyncLifetime
{
    public const string Name = "API integration";
    private const string Password = "IntegrationOnly!123";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly string? _externalConnectionString = Environment.GetEnvironmentVariable("TEAMFLOW_TEST_POSTGRES_CONNECTION");
    private readonly PostgreSqlContainer? _postgres = Environment.GetEnvironmentVariable("TEAMFLOW_TEST_POSTGRES_CONNECTION") is null
        ? new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("teamflow_tests")
            .WithUsername("teamflow")
            .WithPassword(Password)
            .Build()
        : null;
    private readonly string _storagePath = Path.Combine(Path.GetTempPath(), $"teamflow-tests-{Guid.NewGuid():N}");
    private readonly Dictionary<string, string?> _originalEnvironment = new(StringComparer.Ordinal);

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public HttpClient Client { get; private set; } = null!;
    public RecordingEmailSender Emails { get; } = new();
    public Guid AcmeWorkspaceId { get; private set; }
    public Guid OtherWorkspaceId { get; private set; }
    public Guid AcmeProjectId { get; private set; }
    public Guid InviteeUserId { get; private set; }

    public async Task InitializeAsync()
    {
        if (_postgres is not null)
            await _postgres.StartAsync();
        var connectionString = _externalConnectionString ?? _postgres!.GetConnectionString();
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = connectionString,
            ["Jwt:Issuer"] = "teamflow-api-tests",
            ["Jwt:Audience"] = "teamflow-web-tests",
            ["Jwt:SigningKey"] = "teamflow-integration-test-signing-key-2026-only",
            ["Jwt:AccessTokenMinutes"] = "60",
            ["Jwt:RefreshTokenDays"] = "3",
            ["Seed:Enabled"] = "true",
            ["Seed:Password"] = Password,
            ["Database:AutoMigrate"] = "true",
            ["DataProtection:Provider"] = "Postgres",
            ["FileStorage:RootPath"] = _storagePath,
            ["Web:BaseUrl"] = "http://localhost:8080",
            ["GrpcNotifications:Address"] = "http://localhost:5270",
            ["GrpcNotifications:ApiKey"] = "integration-test-notification-grpc-api-key-2026",
            ["Serilog:SeqUrl"] = ""
        };

        foreach (var (key, value) in settings)
        {
            var environmentKey = key.Replace(":", "__", StringComparison.Ordinal);
            _originalEnvironment[environmentKey] = Environment.GetEnvironmentVariable(environmentKey);
            Environment.SetEnvironmentVariable(environmentKey, value);
        }

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(Emails);
                services.PostConfigure<FixedWindowRateLimiterOptions>("auth", options => options.PermitLimit = 1000);
            });
        });
        Client = Factory.CreateClient();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
        var acme = await db.Workspaces.IgnoreQueryFilters().SingleAsync(x => x.Slug == "acme");
        var other = await db.Workspaces.IgnoreQueryFilters().SingleAsync(x => x.Slug == "other");
        AcmeWorkspaceId = acme.Id;
        OtherWorkspaceId = other.Id;
        AcmeProjectId = (await db.Projects.IgnoreQueryFilters().SingleAsync(x => x.WorkspaceId == AcmeWorkspaceId)).Id;
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var invitee = new AppUser
        {
            Email = "invitee@teamflow.test",
            UserName = "invitee@teamflow.test",
            DisplayName = "Integration Invitee",
            EmailConfirmed = true
        };
        var result = await users.CreateAsync(invitee, Password);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(x => x.Description)));
        InviteeUserId = invitee.Id;
    }

    public string TokenFor(string email)
    {
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = users.FindByEmailAsync(email).GetAwaiter().GetResult()
            ?? throw new InvalidOperationException($"Test user {email} was not found.");
        return scope.ServiceProvider.GetRequiredService<JwtTokenService>().CreateAccessToken(user).Token;
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string email, Guid? workspaceId = null, object? body = null)
    {
        var request = new HttpRequestMessage(method, path)
        {
            Content = body switch
            {
                MultipartFormDataContent form => form,
                not null => JsonContent.Create(body, options: JsonOptions),
                _ => null
            }
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenFor(email));
        if (workspaceId.HasValue)
            request.Headers.Add("X-Workspace-Id", workspaceId.Value.ToString());
        return Client.SendAsync(request);
    }

    public Task<T?> ReadAsync<T>(HttpResponseMessage response) => response.Content.ReadFromJsonAsync<T>(JsonOptions);

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        foreach (var (key, value) in _originalEnvironment)
            Environment.SetEnvironmentVariable(key, value);
        if (_postgres is not null)
            await _postgres.DisposeAsync();
        if (Directory.Exists(_storagePath))
            Directory.Delete(_storagePath, recursive: true);
    }

    public sealed class RecordingEmailSender : IEmailSender
    {
        private readonly ConcurrentBag<SentEmail> _sent = [];
        public IReadOnlyCollection<SentEmail> Sent => _sent.ToArray();

        public Task<string> SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
        {
            _sent.Add(new SentEmail(toEmail, subject, body));
            return Task.FromResult(Guid.NewGuid().ToString());
        }

        public async Task<SentEmail> WaitForRecipientAsync(string email, Func<SentEmail, bool> predicate)
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                var match = _sent.LastOrDefault(x =>
                    x.ToEmail.Equals(email, StringComparison.OrdinalIgnoreCase) && predicate(x));
                if (match is not null)
                    return match;
                await Task.Delay(50);
            }
            throw new TimeoutException($"No matching email was delivered to {email}.");
        }
    }

    public sealed record SentEmail(string ToEmail, string Subject, string Body);
}
