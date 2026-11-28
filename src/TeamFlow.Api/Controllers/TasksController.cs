using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TeamFlow.Api.Security;
using TeamFlow.Application.Features.Tasks;
using TeamFlow.Contracts;

namespace TeamFlow.Api.Controllers;

[ApiController]
[Authorize]
[RequireWorkspace]
public sealed class TasksController : ControllerBase
{
    private readonly ISender _sender;

    public TasksController(ISender sender)
    {
        _sender = sender;
    }

    [HttpPost("api/projects/{projectId:guid}/tasks")]
    public async Task<ActionResult<TaskDto>> Create(Guid projectId, CreateTaskRequest request, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new CreateTaskCommand(projectId, request.Title, request.Description, request.Priority, request.AssigneeId), cancellationToken));

    [HttpGet("api/tasks/{taskId:guid}")]
    public async Task<ActionResult<TaskDetailDto>> Details(Guid taskId, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new GetTaskDetailsQuery(taskId), cancellationToken));

    [HttpPut("api/tasks/{taskId:guid}")]
    public async Task<ActionResult<TaskDto>> Update(Guid taskId, UpdateTaskRequest request, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new UpdateTaskCommand(taskId, request.Title, request.Description, request.Priority, request.AssigneeId, request.RowVersion), cancellationToken));

    [HttpPut("api/tasks/{taskId:guid}/move")]
    public async Task<ActionResult<TaskDto>> Move(Guid taskId, MoveTaskRequest request, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new MoveTaskCommand(taskId, request.Status, request.Position, request.RowVersion), cancellationToken));

    [HttpPost("api/tasks/{taskId:guid}/comments")]
    public async Task<ActionResult<CommentDto>> Comment(Guid taskId, CreateCommentRequest request, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new AddCommentCommand(taskId, request.Body), cancellationToken));
}
