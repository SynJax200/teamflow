using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor.Services;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TeamFlow.Web.Services;
using TeamFlow.Web.Shared;
using TaskStatus = TeamFlow.Domain.TaskStatus;

namespace TeamFlow.Web.Tests;

public sealed class TaskEditorTests
{
    [Fact]
    public async Task Save_sends_the_loaded_row_version()
    {
        await using var context = new BunitContext();
        var rowVersion = Guid.NewGuid();
        var task = new TaskDto(Guid.NewGuid(), "Original", "Description", TaskStatus.Todo, TaskPriority.Medium, null, null, 0, DateTime.UtcNow, rowVersion);
        var saved = task with { Title = "Updated", RowVersion = Guid.NewGuid() };
        var handler = new StubHttpHandler(request => request.Method == HttpMethod.Get
            ? JsonResponse("[]")
            : JsonResponse(JsonSerializer.Serialize(saved)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") };
        await ConfigureAsync(context, handler, http);

        var callbackInvoked = false;
        var cut = context.Render<TaskEditor>(parameters => parameters
            .Add(component => component.ProjectId, Guid.NewGuid())
            .Add(component => component.Task, task)
            .Add(component => component.Members, Array.Empty<MembershipDto>())
            .Add(component => component.OnSaved, (TaskDto _) =>
            {
                callbackInvoked = true;
                return Task.CompletedTask;
            })
            .Add(component => component.OnCancel, () => Task.CompletedTask));

        cut.FindAll("input")[0].Input("Updated");
        cut.FindAll("button").Single(button => button.TextContent.Contains("Save task")).Click();

        cut.WaitForState(() => callbackInvoked);
        var request = handler.Requests.Single(x => x.Method == HttpMethod.Put);
        Assert.Equal($"/api/tasks/{task.Id}", request.RequestUri!.AbsolutePath);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        var body = JsonSerializer.Deserialize<UpdateTaskRequest>(handler.Bodies.Single(), options)!;
        Assert.Equal("Updated", body.Title);
        Assert.Equal(rowVersion, body.RowVersion);
    }

    [Fact]
    public async Task Conflict_does_not_invoke_the_saved_callback()
    {
        await using var context = new BunitContext();
        var task = new TaskDto(Guid.NewGuid(), "Original", "Description", TaskStatus.Todo, TaskPriority.Medium, null, null, 0, DateTime.UtcNow, Guid.NewGuid());
        var handler = new StubHttpHandler(request => request.Method == HttpMethod.Get
            ? JsonResponse("[]")
            : JsonResponse("""{"title":"Concurrent update","status":409,"detail":"The task changed."}""", HttpStatusCode.Conflict));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") };
        await ConfigureAsync(context, handler, http);

        var callbackInvoked = false;
        var cut = context.Render<TaskEditor>(parameters => parameters
            .Add(component => component.ProjectId, Guid.NewGuid())
            .Add(component => component.Task, task)
            .Add(component => component.Members, Array.Empty<MembershipDto>())
            .Add(component => component.OnSaved, (TaskDto _) =>
            {
                callbackInvoked = true;
                return Task.CompletedTask;
            })
            .Add(component => component.OnCancel, () => Task.CompletedTask));

        cut.FindAll("button").Single(button => button.TextContent.Contains("Save task")).Click();

        cut.WaitForState(() => handler.Requests.Any(x => x.Method == HttpMethod.Put));
        Assert.False(callbackInvoked);
    }

    private static async Task ConfigureAsync(BunitContext context, StubHttpHandler handler, HttpClient http)
    {
        context.Services.AddMudServices();
        context.Services.AddSingleton<IJSRuntime, TestJSRuntime>();
        var session = new SessionState(http);
        context.Services.AddSingleton(session);
        var api = new ApiClient(http, session, new TestJSRuntime());
        context.Services.AddSingleton(api);
        await session.SignInAsync(new AuthResponse(
            "access-token",
            DateTime.UtcNow.AddHours(1),
            new UserDto(Guid.NewGuid(), "alice@teamflow.dev", "Alice")));
    }

    private static HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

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
