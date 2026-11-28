using TeamFlow.Domain;
using TaskStatus = TeamFlow.Domain.TaskStatus;

namespace TeamFlow.Contracts;

public sealed record TaskDto(
    Guid Id,
    string Title,
    string Description,
    TaskStatus Status,
    TaskPriority Priority,
    Guid? AssigneeId,
    string? AssigneeName,
    decimal Position,
    DateTime UpdatedAt,
    Guid RowVersion);

public sealed record CreateTaskRequest(string Title, string Description, TaskPriority Priority, Guid? AssigneeId);
public sealed record UpdateTaskRequest(string Title, string Description, TaskPriority Priority, Guid? AssigneeId, Guid RowVersion);
public sealed record MoveTaskRequest(TaskStatus Status, decimal Position, Guid RowVersion);
public sealed record TaskDetailDto(
    TaskDto Task,
    IReadOnlyList<CommentDto> Comments,
    IReadOnlyList<AttachmentDto> Attachments,
    IReadOnlyList<ActivityDto> Activity);
