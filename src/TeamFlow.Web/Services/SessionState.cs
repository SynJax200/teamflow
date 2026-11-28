using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Http;
using TeamFlow.Contracts;
using TeamFlow.Domain;

namespace TeamFlow.Web.Services;

public sealed class SessionState(HttpClient http) : AuthenticationStateProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    public UserDto? User { get; private set; }
    public string? AccessToken { get; private set; }
    public DateTime AccessTokenExpiresAt { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public WorkspaceDto? Workspace { get; private set; }
    public IReadOnlyList<WorkspaceDto> Workspaces { get; private set; } = [];
    public bool IsAuthenticated => User is not null && !string.IsNullOrWhiteSpace(AccessToken);
    public bool IsInitialized { get; private set; }
    public event Action? Changed;

    public Task NotifyChangedAsync()
    {
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        return Task.CompletedTask;
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var identity = IsAuthenticated
            ? new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, User!.Id.ToString()), new Claim(ClaimTypes.Name, User.DisplayName), new Claim(ClaimTypes.Email, User.Email)],
                "teamflow")
            : new ClaimsIdentity();
        return Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (IsInitialized)
            return;
        try
        {
            await RefreshAccessAsync(cancellationToken);
            if (IsAuthenticated)
                await LoadWorkspacesAsync(cancellationToken);
        }
        catch (HttpRequestException)
        {
            ClearSession();
        }
        catch (ApiProblemException)
        {
            ClearSession();
        }
        finally
        {
            IsInitialized = true;
            Changed?.Invoke();
        }
    }

    public async Task SignInAsync(AuthResponse response)
    {
        User = response.User;
        AccessToken = response.AccessToken;
        AccessTokenExpiresAt = response.AccessTokenExpiresAt;
        Workspace = null;
        WorkspaceId = null;
        Workspaces = [];
        IsInitialized = true;
        await NotifyChangedAsync();
        await LoadWorkspacesAsync();
        Changed?.Invoke();
    }

    public async Task LoadWorkspacesAsync(CancellationToken cancellationToken = default, Guid? preferredWorkspaceId = null)
    {
        Workspaces = await GetJsonAsync<List<WorkspaceDto>>("workspaces", cancellationToken) ?? [];
        if (Workspaces.Count == 0)
        {
            Workspace = null;
            WorkspaceId = null;
        }
        else if (preferredWorkspaceId is { } preferredId && Workspaces.FirstOrDefault(x => x.Id == preferredId) is { } preferred)
        {
            SelectWorkspace(preferred);
        }
        else if (Workspace is null || !Workspaces.Any(x => x.Id == Workspace.Id))
        {
            SelectWorkspace(Workspaces[0]);
        }
        Changed?.Invoke();
    }

    public void SelectWorkspace(WorkspaceDto workspace)
    {
        Workspace = Workspaces.FirstOrDefault(x => x.Id == workspace.Id) ?? workspace;
        WorkspaceId = Workspace.Id;
        Changed?.Invoke();
    }

    public async Task EnsureAccessAsync(CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
            throw new UnauthorizedAccessException("Sign in to continue.");
        if (AccessTokenExpiresAt <= DateTime.UtcNow.AddSeconds(45))
            await RefreshAccessAsync(cancellationToken);
    }

    public async Task<bool> RefreshAccessAsync(CancellationToken cancellationToken = default)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "auth/refresh");
            request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                ClearSession();
                await NotifyChangedAsync();
                return false;
            }
            var refreshed = await response.Content.ReadFromJsonAsync<RefreshResponse>(JsonOptions, cancellationToken);
            if (refreshed is null)
                throw new InvalidOperationException("Refresh response was empty.");
            AccessToken = refreshed.AccessToken;
            AccessTokenExpiresAt = refreshed.AccessTokenExpiresAt;
            if (User is null)
                User = await GetJsonAsync<UserDto>("auth/me", cancellationToken);
            await NotifyChangedAsync();
            return IsAuthenticated;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "auth/logout");
            request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
            using var response = await http.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
        finally
        {
            ClearSession();
            await NotifyChangedAsync();
        }
    }

    private async Task<T?> GetJsonAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
        if (!string.IsNullOrWhiteSpace(AccessToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AccessToken);
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
    }

    private void ClearSession()
    {
        User = null;
        AccessToken = null;
        Workspace = null;
        WorkspaceId = null;
        Workspaces = [];
    }
}
