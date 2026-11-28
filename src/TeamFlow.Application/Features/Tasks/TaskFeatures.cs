using MediatR;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TaskStatus = TeamFlow.Domain.TaskStatus;

namespace TeamFlow.Application.Features.Tasks;

internal static class TaskAccess
{
    public static async Task<Project> RequireProjectAsync(IAppDbContext db, ITenantContext tenant, Guid projectId, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(tenant);
        return await db.Projects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == projectId && x.WorkspaceId == workspaceId, cancellationToken)
            ?? throw new KeyNotFoundException("Project was not found.");
    }

    public static async Task<TaskItem> RequireTaskAsync(IAppDbContext db, ITenantContext tenant, Guid taskId, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(tenant);
        return await db.Tasks.SingleOrDefaultAsync(x => x.Id == taskId && x.WorkspaceId == workspaceId, cancellationToken)
            ?? throw new KeyNotFoundException("Task was not found.");
    }

    public static async Task ValidateAssigneeAsync(IAppDbContext db, ITenantContext tenant, Guid? assigneeId, CancellationToken cancellationToken)
    {
        if (!assigneeId.HasValue)
            return;
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(tenant);
        var isMember = await db.Memberships.IgnoreQueryFilters().AnyAsync(x => x.WorkspaceId == workspaceId && x.UserId == assigneeId.Value && x.Status == MembershipStatus.Active, cancellationToken);
        if (!isMember)
            throw new InvalidOperationException("Assignee must be an active member of this workspace.");
    }
}

public sealed record CreateTaskCommand(Guid ProjectId, string Title, string Description, TaskPriority Priority, Guid? AssigneeId) : IRequest<TaskDto>;

public sealed class CreateTaskCommandHandler : IRequestHandler<CreateTaskCommand, TaskDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IUserDirectory _users;
    private readonly INotificationService _notifications;

    public CreateTaskCommandHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, INotificationService notifications)
    {
        _db = db;
        _tenant = tenant;
        _users = users;
        _notifications = notifications;
    }

    public async Task<TaskDto> Handle(CreateTaskCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanWrite(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        var project = await TaskAccess.RequireProjectAsync(_db, _tenant, request.ProjectId, cancellationToken);
        await TaskAccess.ValidateAssigneeAsync(_db, _tenant, request.AssigneeId, cancellationToken);
        var maxPosition = await _db.Tasks.Where(x => x.ProjectId == project.Id && x.WorkspaceId == workspaceId && x.Status == TaskStatus.Todo)
            .Select(x => (decimal?)x.Position)
            .MaxAsync(cancellationToken);
        var position = (maxPosition ?? 0m) + 1000m;
        var task = new TaskItem(workspaceId, project.Id, request.Title, request.Description, request.Priority, position);
        if (request.AssigneeId.HasValue)
            task.Assign(request.AssigneeId);
        _db.Tasks.Add(task);
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "task.created", nameof(TaskItem), task.Id));
        NotificationDto? assignmentNotification = null;
        if (request.AssigneeId.HasValue && request.AssigneeId != actorId)
        {
            var notification = new Notification(workspaceId, request.AssigneeId.Value, "task.assigned", $"You were assigned to task: {task.Title}", $"/projects/{project.Id}");
            _db.Notifications.Add(notification);
            assignmentNotification = new NotificationDto(notification.Id, notification.Type, notification.Message, notification.Link, notification.CreatedAt, notification.ReadAt);
        }
        await _db.SaveChangesAsync(cancellationToken);
        var assignee = request.AssigneeId.HasValue ? await _users.FindByIdAsync(request.AssigneeId.Value, cancellationToken) : null;
        var dto = Mapping.ToTaskDto(task, assignee);
        await _notifications.SendToProjectAsync(project.Id, "TaskChanged", dto, cancellationToken);
        if (assignmentNotification is not null)
            await _notifications.SendToUserAsync(request.AssigneeId!.Value, "Notification", assignmentNotification, cancellationToken);
        return dto;
    }
}

public sealed record UpdateTaskCommand(Guid TaskId, string Title, string Description, TaskPriority Priority, Guid? AssigneeId, Guid RowVersion) : IRequest<TaskDto>;

public sealed class UpdateTaskCommandHandler : IRequestHandler<UpdateTaskCommand, TaskDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IUserDirectory _users;
    private readonly INotificationService _notifications;

    public UpdateTaskCommandHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, INotificationService notifications)
    {
        _db = db;
        _tenant = tenant;
        _users = users;
        _notifications = notifications;
    }

    public async Task<TaskDto> Handle(UpdateTaskCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanWrite(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        var task = await TaskAccess.RequireTaskAsync(_db, _tenant, request.TaskId, cancellationToken);
        if (task.RowVersion != request.RowVersion)
            throw new DbUpdateConcurrencyException("The task changed before this update completed.");
        await TaskAccess.ValidateAssigneeAsync(_db, _tenant, request.AssigneeId, cancellationToken);
        var previousAssigneeId = task.AssigneeId;
        task.UpdateDetails(request.Title, request.Description, request.Priority, request.AssigneeId);
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "task.updated", nameof(TaskItem), task.Id));
        NotificationDto? assignmentNotification = null;
        if (request.AssigneeId.HasValue && request.AssigneeId != previousAssigneeId && request.AssigneeId != actorId)
        {
            var notification = new Notification(workspaceId, request.AssigneeId.Value, "task.assigned", $"You were assigned to task: {task.Title}", $"/projects/{task.ProjectId}");
            _db.Notifications.Add(notification);
            assignmentNotification = new NotificationDto(notification.Id, notification.Type, notification.Message, notification.Link, notification.CreatedAt, notification.ReadAt);
        }
        await _db.SaveChangesAsync(cancellationToken);
        var assignee = request.AssigneeId.HasValue ? await _users.FindByIdAsync(request.AssigneeId.Value, cancellationToken) : null;
        var dto = Mapping.ToTaskDto(task, assignee);
        await _notifications.SendToProjectAsync(task.ProjectId, "TaskChanged", dto, cancellationToken);
        if (assignmentNotification is not null)
            await _notifications.SendToUserAsync(request.AssigneeId!.Value, "Notification", assignmentNotification, cancellationToken);
        return dto;
    }
}

public sealed record MoveTaskCommand(Guid TaskId, TaskStatus Status, decimal Position, Guid RowVersion) : IRequest<TaskDto>;

public sealed class MoveTaskCommandHandler : IRequestHandler<MoveTaskCommand, TaskDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IUserDirectory _users;
    private readonly INotificationService _notifications;

    public MoveTaskCommandHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users, INotificationService notifications)
    {
        _db = db;
        _tenant = tenant;
        _users = users;
        _notifications = notifications;
    }

    public async Task<TaskDto> Handle(MoveTaskCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanWrite(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        var task = await TaskAccess.RequireTaskAsync(_db, _tenant, request.TaskId, cancellationToken);
        if (task.RowVersion != request.RowVersion)
            throw new DbUpdateConcurrencyException("The task changed before this move completed.");
        task.MoveTo(request.Status);
        task.ChangePosition(request.Position);
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "task.moved", nameof(TaskItem), task.Id, $"{{\"status\":\"{task.Status}\",\"position\":{task.Position}}}"));
        await _db.SaveChangesAsync(cancellationToken);
        var assignee = task.AssigneeId.HasValue ? await _users.FindByIdAsync(task.AssigneeId.Value, cancellationToken) : null;
        var dto = Mapping.ToTaskDto(task, assignee);
        await _notifications.SendToProjectAsync(task.ProjectId, "TaskChanged", dto, cancellationToken);
        return dto;
    }
}

public sealed record GetTaskDetailsQuery(Guid TaskId) : IRequest<TaskDetailDto>;

public sealed class GetTaskDetailsQueryHandler : IRequestHandler<GetTaskDetailsQuery, TaskDetailDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IUserDirectory _users;

    public GetTaskDetailsQueryHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users)
    {
        _db = db;
        _tenant = tenant;
        _users = users;
    }

    public async Task<TaskDetailDto> Handle(GetTaskDetailsQuery request, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(_tenant);
        var task = await TaskAccess.RequireTaskAsync(_db, _tenant, request.TaskId, cancellationToken);
        var comments = await _db.Comments.AsNoTracking().Where(x => x.WorkspaceId == workspaceId && x.TaskId == task.Id).OrderBy(x => x.CreatedAt).ToListAsync(cancellationToken);
        var attachments = await _db.Attachments.AsNoTracking().Where(x => x.WorkspaceId == workspaceId && x.TaskId == task.Id).OrderByDescending(x => x.CreatedAt).ToListAsync(cancellationToken);
        var activity = await _db.ActivityLogs.AsNoTracking().Where(x => x.WorkspaceId == workspaceId && x.EntityType == nameof(TaskItem) && x.EntityId == task.Id).OrderByDescending(x => x.Timestamp).Take(50).ToListAsync(cancellationToken);
        var userIds = new List<Guid> { task.AssigneeId ?? Guid.Empty };
        userIds.AddRange(comments.Select(x => x.AuthorId));
        userIds.AddRange(activity.Select(x => x.ActorId));
        var users = (await _users.GetByIdsAsync(userIds.Where(x => x != Guid.Empty).Distinct().ToList(), cancellationToken)).ToDictionary(x => x.Id);
        var taskDto = Mapping.ToTaskDto(task, task.AssigneeId.HasValue && users.TryGetValue(task.AssigneeId.Value, out var assignee) ? assignee : null);
        var commentDtos = comments.Select(x => new CommentDto(x.Id, x.Body, x.AuthorId, users.GetValueOrDefault(x.AuthorId)?.DisplayName ?? "Unknown", x.CreatedAt)).ToList();
        var attachmentDtos = attachments.Select(x => new AttachmentDto(x.Id, x.FileName, x.Size, x.ContentType, x.CreatedAt)).ToList();
        var activityDtos = activity.Select(x => new ActivityDto(x.Id, x.Action, x.EntityType, x.EntityId, users.GetValueOrDefault(x.ActorId)?.DisplayName ?? "Unknown", x.Timestamp, x.MetadataJson)).ToList();
        return new TaskDetailDto(taskDto, commentDtos, attachmentDtos, activityDtos);
    }
}

public sealed record AddCommentCommand(Guid TaskId, string Body) : IRequest<CommentDto>;

public sealed class AddCommentCommandHandler : IRequestHandler<AddCommentCommand, CommentDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly IUserDirectory _users;
    private readonly INotificationService _notifications;

    public AddCommentCommandHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser, IUserDirectory users, INotificationService notifications)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
        _users = users;
        _notifications = notifications;
    }

    public async Task<CommentDto> Handle(AddCommentCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanWrite(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        var task = await TaskAccess.RequireTaskAsync(_db, _tenant, request.TaskId, cancellationToken);
        var comment = new Comment(workspaceId, task.Id, actorId, request.Body);
        _db.Comments.Add(comment);
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "task.comment_added", nameof(TaskItem), task.Id));
        NotificationDto? commentNotification = null;
        if (task.AssigneeId.HasValue && task.AssigneeId != actorId)
        {
            var notification = new Notification(workspaceId, task.AssigneeId.Value, "task.comment", $"New comment on task: {task.Title}", $"/projects/{task.ProjectId}");
            _db.Notifications.Add(notification);
            commentNotification = new NotificationDto(notification.Id, notification.Type, notification.Message, notification.Link, notification.CreatedAt, notification.ReadAt);
        }
        await _db.SaveChangesAsync(cancellationToken);
        var author = await _users.FindByIdAsync(actorId, cancellationToken);
        var dto = new CommentDto(comment.Id, comment.Body, comment.AuthorId, author?.DisplayName ?? "Unknown", comment.CreatedAt);
        await _notifications.SendToProjectAsync(task.ProjectId, "CommentAdded", dto, cancellationToken);
        if (commentNotification is not null)
            await _notifications.SendToUserAsync(task.AssigneeId!.Value, "Notification", commentNotification, cancellationToken);
        return dto;
    }
}
