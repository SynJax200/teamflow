using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Components.WebAssembly.Http;
using Microsoft.JSInterop;
using TeamFlow.Web.Services;

namespace TeamFlow.Web.Services;

public sealed class ApiClient(HttpClient http, SessionState session, Microsoft.JSInterop.IJSRuntime js)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string BaseUrl => http.BaseAddress?.ToString() ?? "/";

    public Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Get, path, null, cancellationToken);

    public Task<T?> PostAsync<T>(string path, object? body = null, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Post, path, body, cancellationToken);

    public Task<T?> PostAnonymousAsync<T>(string path, object? body = null, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Post, path, body, cancellationToken, requireAuthentication: false);

    public Task<T?> PutAsync<T>(string path, object? body = null, CancellationToken cancellationToken = default) =>
        SendAsync<T>(HttpMethod.Put, path, body, cancellationToken);

    public Task DeleteAsync(string path, CancellationToken cancellationToken = default) =>
        SendAsync<object?>(HttpMethod.Delete, path, null, cancellationToken);

    public Task<byte[]> DownloadAsync(string path, string fileName, CancellationToken cancellationToken = default) =>
        SendBinaryAsync(path, fileName, cancellationToken);

    public async Task<T?> UploadAsync<T>(string path, Stream content, string fileName, string contentType, CancellationToken cancellationToken = default)
    {
        await session.EnsureAccessAsync();
        using var form = new MultipartFormDataContent();
        using var file = new StreamContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = form };
        ApplyHeaders(request);
        using var response = await http.SendAsync(request, cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    private async Task<T?> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken, bool requireAuthentication = true)
    {
        if (requireAuthentication)
            await session.EnsureAccessAsync();
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
            request.Content = JsonContent.Create(body, options: JsonOptions);
        ApplyHeaders(request);
        var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized && session.IsAuthenticated && await session.RefreshAccessAsync(cancellationToken))
        {
            response.Dispose();
            using var retry = new HttpRequestMessage(method, path);
            if (body is not null)
                retry.Content = JsonContent.Create(body, options: JsonOptions);
            ApplyHeaders(retry);
            response = await http.SendAsync(retry, cancellationToken);
        }
        return await ReadAsync<T>(response, cancellationToken);
    }

    private async Task<byte[]> SendBinaryAsync(string path, string fileName, CancellationToken cancellationToken)
    {
        await session.EnsureAccessAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        ApplyHeaders(request);
        var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized && await session.RefreshAccessAsync(cancellationToken))
        {
            response.Dispose();
            using var retry = new HttpRequestMessage(HttpMethod.Get, path);
            ApplyHeaders(retry);
            response = await http.SendAsync(retry, cancellationToken);
        }
        await EnsureSuccessAsync(response);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        await js.InvokeVoidAsync("teamFlowInterop.downloadFile", fileName, bytes);
        return bytes;
    }

    private void ApplyHeaders(HttpRequestMessage request)
    {
        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
        if (session.WorkspaceId is { } workspaceId)
            request.Headers.Add("X-Workspace-Id", workspaceId.ToString());
        if (!string.IsNullOrWhiteSpace(session.AccessToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    }

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await EnsureSuccessAsync(response);
        if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
            return default;
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;
        var body = await response.Content.ReadAsStringAsync();
        string detail = "The request could not be completed.";
        Dictionary<string, string[]>? errors = null;
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.TryGetProperty("detail", out var detailElement))
                detail = detailElement.GetString() ?? detail;
            if (root.TryGetProperty("errors", out var errorsElement))
                errors = errorsElement.Deserialize<Dictionary<string, string[]>>();
        }
        catch (JsonException)
        {
        }
        throw new ApiProblemException((int)response.StatusCode, detail, errors);
    }
}

public sealed class ApiProblemException(int statusCode, string message, Dictionary<string, string[]>? errors = null)
    : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public Dictionary<string, string[]>? Errors { get; } = errors;
}
