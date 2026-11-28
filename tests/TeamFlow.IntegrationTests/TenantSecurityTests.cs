using System.Net;
using FluentAssertions;
using TeamFlow.Contracts;
using TeamFlow.Domain;

namespace TeamFlow.IntegrationTests;

[Collection(ApiFixture.Name)]
public sealed class TenantSecurityTests(ApiFixture fixture)
{
    [Theory]
    [InlineData("alice@teamflow.dev")]
    [InlineData("charlie@teamflow.dev")]
    public async Task Workspace_header_does_not_grant_cross_tenant_access(string email)
    {
        var workspaceId = email.StartsWith("alice") ? fixture.OtherWorkspaceId : fixture.AcmeWorkspaceId;

        var response = await fixture.SendAsync(HttpMethod.Get, $"api/workspaces/{workspaceId}/members", email, workspaceId);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Missing_workspace_header_is_rejected()
    {
        var response = await fixture.SendAsync(HttpMethod.Get, $"api/workspaces/{fixture.AcmeWorkspaceId}/members", "alice@teamflow.dev");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Outsider_cannot_mutate_a_guessed_task_id()
    {
        var create = await fixture.SendAsync(
            HttpMethod.Post,
            $"api/projects/{fixture.AcmeProjectId}/tasks",
            "alice@teamflow.dev",
            fixture.AcmeWorkspaceId,
            new CreateTaskRequest("Tenant write guard", "Must remain unchanged", TaskPriority.Medium, null));
        create.StatusCode.Should().Be(HttpStatusCode.OK);
        var task = await fixture.ReadAsync<TaskDto>(create);

        var update = await fixture.SendAsync(
            HttpMethod.Put,
            $"api/tasks/{task!.Id}",
            "charlie@teamflow.dev",
            fixture.AcmeWorkspaceId,
            new UpdateTaskRequest("Cross-tenant overwrite", task.Description, task.Priority, task.AssigneeId, task.RowVersion));

        update.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var verify = await fixture.SendAsync(HttpMethod.Get, $"api/projects/{fixture.AcmeProjectId}/board", "alice@teamflow.dev", fixture.AcmeWorkspaceId);
        var board = await fixture.ReadAsync<BoardDto>(verify);
        board!.Columns.SelectMany(x => x.Tasks).Single(x => x.Id == task.Id).Title.Should().Be("Tenant write guard");
    }

    [Fact]
    public async Task Member_cannot_perform_an_admin_project_action()
    {
        var response = await fixture.SendAsync(
            HttpMethod.Post,
            $"api/projects/{fixture.AcmeProjectId}/archive",
            "bob@teamflow.dev",
            fixture.AcmeWorkspaceId);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Read_only_member_cannot_create_tasks()
    {
        var response = await fixture.SendAsync(
            HttpMethod.Post,
            $"api/projects/{fixture.AcmeProjectId}/tasks",
            "dave@teamflow.dev",
            fixture.AcmeWorkspaceId,
            new CreateTaskRequest("Forbidden", "Must not be created", TaskPriority.Medium, null));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Read_only_member_can_read_board()
    {
        var response = await fixture.SendAsync(HttpMethod.Get, $"api/projects/{fixture.AcmeProjectId}/board", "dave@teamflow.dev", fixture.AcmeWorkspaceId);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var board = await fixture.ReadAsync<BoardDto>(response);
        board.Should().NotBeNull();
    }
}
