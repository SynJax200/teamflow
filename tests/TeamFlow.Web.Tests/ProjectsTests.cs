using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor.Services;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TeamFlow.Web.Layout;
using TeamFlow.Web.Pages;
using TeamFlow.Web.Services;

namespace TeamFlow.Web.Tests;

public sealed class ProjectsTests
{
    [Fact]
    public async Task Layout_renders_body_for_authenticated_user_without_workspace()
    {
        await using var context = new BunitContext();
        context.Services.AddMudServices();
        context.Services.AddAuthorizationCore();
        context.Services.AddSingleton<IAuthorizationService, AllowAllAuthorizationService>();
        context.Services.AddSingleton<IJSRuntime, TestJSRuntime>();
        using var http = new HttpClient(new StubHttpHandler(_ => JsonResponse("[]")))
        {
            BaseAddress = new Uri("http://localhost/api/")
        };
        var session = new SessionState(http);
        context.Services.AddSingleton(session);
        context.Services.AddSingleton(new ApiClient(http, session, new TestJSRuntime()));
        context.Services.AddSingleton(new BoardRealtimeOptions("http://localhost/hubs/board"));
        context.Services.AddSingleton<BoardRealtimeClient>();

        var authenticationState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "test"))));
        var cut = context.Render<MainLayout>(parameters =>
        {
            parameters.AddCascadingValue(authenticationState);
            parameters.Add(p => p.Body, (RenderFragment)(builder =>
                builder.AddMarkupContent(0, "<div id='layout-body'>body</div>")));
        });

        Assert.Single(cut.FindAll("#layout-body"));
    }

    [Fact]
    public async Task Edit_sends_project_name_and_description()
    {
        await using var context = new BunitContext();
        var workspace = new WorkspaceDto(Guid.NewGuid(), "Acme", "acme", WorkspaceRole.Owner);
        var project = new ProjectDto(Guid.NewGuid(), "Original", "Original description", ProjectStatus.Active, DateTime.UtcNow, 0);
        var updated = project with { Name = "Updated", Description = "Updated description" };
        var current = project;
        var handler = new StubHttpHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == $"/api/projects/{project.Id}" && request.Method == HttpMethod.Put)
            {
                current = updated;
                return JsonResponse(JsonSerializer.Serialize(updated));
            }
            var json = path == "/api/workspaces"
                ? JsonSerializer.Serialize(new[] { workspace })
                : path == $"/api/workspaces/{workspace.Id}/projects"
                    ? JsonSerializer.Serialize(new[] { current })
                    : JsonSerializer.Serialize(updated);
            return JsonResponse(json);
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") };
        await ConfigureAsync(context, http, workspace);
        var cut = context.Render<Projects>();
        cut.WaitForState(() => cut.FindAll("[data-project-id]").Count == 1);

        cut.Find("button[aria-label='Edit project']").Click();
        cut.Find("input").Input("Updated");
        cut.Find("textarea").Input("Updated description");
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Save project").Click();

        cut.WaitForState(() => handler.Requests.Any(x => x.Method == HttpMethod.Put));
        var request = handler.Requests.Single(x => x.Method == HttpMethod.Put);
        Assert.Equal($"/api/projects/{project.Id}", request.RequestUri!.AbsolutePath);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var body = JsonSerializer.Deserialize<UpdateProjectRequest>(handler.Bodies.Single(), options)!;
        Assert.Equal("Updated", body.Name);
        Assert.Equal("Updated description", body.Description);
        cut.WaitForState(() => cut.FindAll("[data-project-id]").Single().TextContent.Contains("Updated", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Read_only_members_do_not_see_project_edit_actions()
    {
        await using var context = new BunitContext();
        var workspace = new WorkspaceDto(Guid.NewGuid(), "Acme", "acme", WorkspaceRole.ReadOnly);
        var project = new ProjectDto(Guid.NewGuid(), "Original", "Description", ProjectStatus.Active, DateTime.UtcNow, 0);
        var handler = new StubHttpHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            var json = path == "/api/workspaces"
                ? JsonSerializer.Serialize(new[] { workspace })
                : JsonSerializer.Serialize(new[] { project });
            return JsonResponse(json);
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") };
        await ConfigureAsync(context, http, workspace);
        var cut = context.Render<Projects>();
        cut.WaitForState(() => cut.FindAll("[data-project-id]").Count == 1);

        Assert.Empty(cut.FindAll("button[aria-label='Edit project']"));
        Assert.Empty(cut.FindAll("button[aria-label='Archive project']"));
    }

    private static async Task ConfigureAsync(BunitContext context, HttpClient http, WorkspaceDto workspace)
    {
        context.Services.AddMudServices();
        context.Services.AddSingleton<IJSRuntime, TestJSRuntime>();
        var session = new SessionState(http);
        context.Services.AddSingleton(session);
        context.Services.AddSingleton(new ApiClient(http, session, new TestJSRuntime()));
        await session.SignInAsync(new AuthResponse(
            "access-token",
            DateTime.UtcNow.AddHours(1),
            new UserDto(Guid.NewGuid(), "alice@teamflow.dev", "Alice")));
        session.SelectWorkspace(workspace);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class AllowAllAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            IEnumerable<IAuthorizationRequirement> requirements) =>
            Task.FromResult(AuthorizationResult.Success());

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            string policyName) =>
            Task.FromResult(AuthorizationResult.Success());
    }

    private sealed class TestJSRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string> Bodies { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (request.Content is not null)
                Bodies.Add(request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult());
            return Task.FromResult(responder(request));
        }
    }
}
