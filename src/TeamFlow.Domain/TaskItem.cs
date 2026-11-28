using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public class TaskItem : Entity, ITenantOwned
{
    private static readonly Dictionary<TaskStatus, TaskStatus[]> AllowedTransitions = new()
    {
        [TaskStatus.Todo] = [TaskStatus.InProgress],
        [TaskStatus.InProgress] = [TaskStatus.Todo, TaskStatus.Review],
        [TaskStatus.Review] = [TaskStatus.InProgress, TaskStatus.Done],
        [TaskStatus.Done] = [TaskStatus.Review]
    };

    public Guid WorkspaceId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public TaskStatus Status { get; private set; } = TaskStatus.Todo;
    public TaskPriority Priority { get; private set; } = TaskPriority.Medium;
    public Guid? AssigneeId { get; private set; }
    public decimal Position { get; private set; }
    public DateTime UpdatedAt { get; private set; } = DateTime.UtcNow;
    public Guid RowVersion { get; private set; } = Guid.NewGuid();

    private TaskItem()
    {
    }

    public TaskItem(Guid workspaceId, Guid projectId, string title, string description, TaskPriority priority, decimal position)
    {
        if (workspaceId == Guid.Empty || projectId == Guid.Empty)
            throw new DomainException("Workspace and project are required.");
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("Task title is required.");
        if (title.Trim().Length > 200)
            throw new DomainException("Task title cannot exceed 200 characters.");
        if (!Enum.IsDefined(priority))
            throw new DomainException("Unknown task priority.");

        WorkspaceId = workspaceId;
        ProjectId = projectId;
        Title = title.Trim();
        Description = description?.Trim() ?? string.Empty;
        Priority = priority;
        Position = position;
    }

    public void UpdateDetails(string title, string description, TaskPriority priority, Guid? assigneeId)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("Task title is required.");
        if (title.Trim().Length > 200)
            throw new DomainException("Task title cannot exceed 200 characters.");
        if (!Enum.IsDefined(priority))
            throw new DomainException("Unknown task priority.");

        Title = title.Trim();
        Description = description?.Trim() ?? string.Empty;
        Priority = priority;
        AssigneeId = assigneeId;
        Touch();
    }

    public void Assign(Guid? assigneeId)
    {
        AssigneeId = assigneeId;
        Touch();
    }

    public void MoveTo(TaskStatus status)
    {
        if (!Enum.IsDefined(status))
            throw new DomainException("Unknown task status.");
        if (Status == status)
            return;
        if (!AllowedTransitions.TryGetValue(Status, out var allowed) || !allowed.Contains(status))
            throw new DomainException($"Cannot move a task directly from {Status} to {status}.");

        Status = status;
        Touch();
    }

    public void ChangePosition(decimal position)
    {
        if (position < 0)
            throw new DomainException("Task position cannot be negative.");
        Position = position;
        Touch();
    }

    private void Touch()
    {
        UpdatedAt = DateTime.UtcNow;
        RowVersion = Guid.NewGuid();
    }
}
