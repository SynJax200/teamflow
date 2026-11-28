using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public class Notification : Entity, ITenantOwned
{
    public Guid WorkspaceId { get; private set; }
    public Guid UserId { get; private set; }
    public string Type { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public string? Link { get; private set; }
    public DateTime? ReadAt { get; private set; }

    private Notification()
    {
    }

    public Notification(Guid workspaceId, Guid userId, string type, string message, string? link = null)
    {
        if (workspaceId == Guid.Empty || userId == Guid.Empty)
            throw new DomainException("Workspace and user are required.");
        WorkspaceId = workspaceId;
        UserId = userId;
        Type = type;
        Message = message;
        Link = link;
    }

    public void MarkRead() => ReadAt = DateTime.UtcNow;
}
