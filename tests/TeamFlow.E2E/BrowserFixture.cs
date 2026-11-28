using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Playwright;
using TeamFlow.Contracts;
using Xunit;

namespace TeamFlow.E2E;

[CollectionDefinition("Browser E2E")]
public sealed class BrowserCollection : ICollectionFixture<BrowserFixture>;

public sealed class BrowserFixture : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string WebBaseUrl { get; } = Environment.GetEnvironmentVariable("TEAMFLOW_E2E_BASE_URL")?.TrimEnd('/') ?? "http://localhost:8080";
    public string ApiBaseUrl { get; } = Environment.GetEnvironmentVariable("TEAMFLOW_E2E_API_BASE_URL")?.TrimEnd('/') ?? "http://localhost:5297";
    public string Email { get; } = Environment.GetEnvironmentVariable("TEAMFLOW_E2E_EMAIL") ?? "alice@teamflow.dev";
    public string Password { get; } = Environment.GetEnvironmentVariable("TEAMFLOW_E2E_PASSWORD") ?? "LocalDevOnly!123";

    public IPlaywright Playwright { get; private set; } = null!;
    public IBrowser Browser { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        Browser = await Playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
    }

    public async Task<IBrowserContext> NewContextAsync(Action<BrowserNewContextOptions>? configure = null)
    {
        var options = new BrowserNewContextOptions { BaseURL = WebBaseUrl };
        configure?.Invoke(options);
        return await Browser.NewContextAsync(options);
    }

    public async Task SignInAsync(IPage page, string returnUrl = "/", string? email = null, string? password = null)
    {
        await page.GotoAsync($"/login?returnUrl={Uri.EscapeDataString(returnUrl)}");
        await page.GetByLabel("Email").FillAsync(email ?? Email);
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(password ?? Password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await page.WaitForURLAsync(url => !new Uri(url).AbsolutePath.Equals("/login", StringComparison.Ordinal));
        await page.Locator(".mud-main-content").WaitForAsync();
    }

    public async Task<TestUser> RegisterUserAsync(string? email = null, string? password = null)
    {
        email ??= $"e2e-{Guid.NewGuid():N}@teamflow.test";
        password ??= "BrowserOnly!2026";
        var api = await Playwright.APIRequest.NewContextAsync(new APIRequestNewContextOptions { BaseURL = ApiBaseUrl });
        try
        {
            var response = await api.PostAsync("api/auth/register", new()
            {
                DataObject = new { email, displayName = $"Browser user {email[..email.IndexOf('@')]}" , password }
            });
            await EnsureSuccessAsync(response);
            var auth = await ReadJsonAsync<AuthResponse>(response);
            return new TestUser(email, password, auth.User.Id);
        }
        finally
        {
            await api.DisposeAsync();
        }
    }

    public async Task<string> RequestPasswordResetTokenAsync(string email)
    {
        var api = await Playwright.APIRequest.NewContextAsync(new APIRequestNewContextOptions { BaseURL = ApiBaseUrl });
        try
        {
            var response = await api.PostAsync("api/auth/forgot-password", new() { DataObject = new { email } });
            await EnsureSuccessAsync(response);
            using var body = JsonDocument.Parse(await response.TextAsync());
            return body.RootElement.GetProperty("resetToken").GetString()
                ?? throw new InvalidOperationException("Development reset token was empty.");
        }
        finally
        {
            await api.DisposeAsync();
        }
    }

    public async Task<ApiSession> CreateApiSessionAsync(string? email = null, string? password = null)
    {
        var api = await Playwright.APIRequest.NewContextAsync(new APIRequestNewContextOptions { BaseURL = ApiBaseUrl });
        var login = await api.PostAsync("api/auth/login", new() { DataObject = new { email = email ?? Email, password = password ?? Password } });
        await EnsureSuccessAsync(login);
        var auth = await ReadJsonAsync<AuthResponse>(login);
        var workspaces = await api.GetAsync("api/workspaces", new()
        {
            Headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {auth.AccessToken}" }
        });
        await EnsureSuccessAsync(workspaces);
        var all = await ReadJsonAsync<List<WorkspaceDto>>(workspaces);
        var workspace = all.FirstOrDefault(x => x.Slug == "acme") ?? all.First();
        return new ApiSession(api, auth.AccessToken, workspace.Id);
    }

    public async Task<WorkspaceDto> CreateWorkspaceAsync(string? email = null, string? password = null)
    {
        var api = await Playwright.APIRequest.NewContextAsync(new APIRequestNewContextOptions { BaseURL = ApiBaseUrl });
        try
        {
            var login = await api.PostAsync("api/auth/login", new() { DataObject = new { email = email ?? Email, password = password ?? Password } });
            await EnsureSuccessAsync(login);
            var auth = await ReadJsonAsync<AuthResponse>(login);
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var response = await api.PostAsync("api/workspaces", new()
            {
                Headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {auth.AccessToken}" },
                DataObject = new { name = $"ZZ E2E workspace {suffix}", slug = $"e2e-{suffix}" }
            });
            await EnsureSuccessAsync(response);
            return await ReadJsonAsync<WorkspaceDto>(response);
        }
        finally
        {
            await api.DisposeAsync();
        }
    }

    public async Task<(ProjectDto Project, TaskDto Task)> CreateProjectWithTaskAsync(string? email = null, string? password = null)
    {
        var session = await CreateApiSessionAsync(email, password);
        await using var api = session.Api;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var projectResponse = await session.Api.PostAsync("api/projects", new()
        {
            Headers = session.Headers,
            DataObject = new { name = $"E2E project {suffix}", description = "Disposable browser verification project" }
        });
        await EnsureSuccessAsync(projectResponse);
        var project = await ReadJsonAsync<ProjectDto>(projectResponse);
        var taskResponse = await session.Api.PostAsync($"api/projects/{project.Id}/tasks", new()
        {
            Headers = session.Headers,
            DataObject = new { title = $"E2E task {suffix}", description = "Two-browser concurrency verification", priority = "Medium", assigneeId = (Guid?)null }
        });
        await EnsureSuccessAsync(taskResponse);
        var task = await ReadJsonAsync<TaskDto>(taskResponse);
        return (project, task);
    }

    private static async Task EnsureSuccessAsync(IAPIResponse response) =>
        Assert.True(response.Ok, await response.TextAsync());

    private static async Task<T> ReadJsonAsync<T>(IAPIResponse response) =>
        JsonSerializer.Deserialize<T>(await response.TextAsync(), JsonOptions)
        ?? throw new InvalidOperationException("API response was empty.");

    public async Task DisposeAsync()
    {
        await Browser.CloseAsync();
        Playwright.Dispose();
    }
}

public sealed record TestUser(string Email, string Password, Guid Id);

public sealed record ApiSession(IAPIRequestContext Api, string AccessToken, Guid WorkspaceId)
{
    public Dictionary<string, string> Headers => new()
    {
        ["Authorization"] = $"Bearer {AccessToken}",
        ["X-Workspace-Id"] = WorkspaceId.ToString()
    };
}
