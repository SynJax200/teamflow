using System.Net;
using FluentAssertions;
using TeamFlow.Contracts;
using TaskPriority = TeamFlow.Domain.TaskPriority;
using TaskStatus = TeamFlow.Domain.TaskStatus;

namespace TeamFlow.IntegrationTests;

[Collection(ApiFixture.Name)]
public sealed class TaskConcurrencyTests(ApiFixture fixture)
{
    [Fact]
    public async Task Stale_update_returns_conflict_and_preserves_latest_value()
    {
        var created = await CreateTaskAsync();
        var update = new UpdateTaskRequest("First update", "Description", TaskPriority.High, null, created.RowVersion);
        var first = await fixture.SendAsync(HttpMethod.Put, $"api/tasks/{created.Id}", "alice@teamflow.dev", fixture.AcmeWorkspaceId, update);
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        var stale = await fixture.SendAsync(HttpMethod.Put, $"api/tasks/{created.Id}", "alice@teamflow.dev", fixture.AcmeWorkspaceId, update);
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var latest = await fixture.SendAsync(HttpMethod.Get, $"api/tasks/{created.Id}", "alice@teamflow.dev", fixture.AcmeWorkspaceId);
        var detail = await fixture.ReadAsync<TaskDetailDto>(latest);
        detail!.Task.Title.Should().Be("First update");
        detail.Task.RowVersion.Should().NotBe(created.RowVersion);
    }

    [Fact]
    public async Task Stale_move_returns_conflict()
    {
        var created = await CreateTaskAsync();
        var move = new MoveTaskRequest(TaskStatus.InProgress, 1000, created.RowVersion);
        var first = await fixture.SendAsync(HttpMethod.Put, $"api/tasks/{created.Id}/move", "alice@teamflow.dev", fixture.AcmeWorkspaceId, move);
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        var stale = await fixture.SendAsync(HttpMethod.Put, $"api/tasks/{created.Id}/move", "alice@teamflow.dev", fixture.AcmeWorkspaceId, move);
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Invalid_transition_returns_domain_error()
    {
        var created = await CreateTaskAsync();
        var response = await fixture.SendAsync(
            HttpMethod.Put,
            $"api/tasks/{created.Id}/move",
            "alice@teamflow.dev",
            fixture.AcmeWorkspaceId,
            new MoveTaskRequest(TaskStatus.Done, 1000, created.RowVersion));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    private async Task<TaskDto> CreateTaskAsync()
    {
        var response = await fixture.SendAsync(
            HttpMethod.Post,
            $"api/projects/{fixture.AcmeProjectId}/tasks",
            "alice@teamflow.dev",
            fixture.AcmeWorkspaceId,
            new CreateTaskRequest($"Concurrency {Guid.NewGuid():N}", "Integration task", TaskPriority.Medium, null));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await fixture.ReadAsync<TaskDto>(response))!;
    }
}
