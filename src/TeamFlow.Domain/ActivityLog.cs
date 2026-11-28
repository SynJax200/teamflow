namespace TeamFlow.Domain;

public class ActivityLog : Entity, ITenantOwned
{
    public Guid WorkspaceId { get; private set; }
    public Guid ActorId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string EntityType { get; private set; } = string.Empty;
    public Guid EntityId { get; private set; }
    public string? MetadataJson { get; private set; }
    public DateTime Timestamp { get; private set; } = DateTime.UtcNow;

    private ActivityLog()
    {
    }

    public ActivityLog(Guid workspaceId, Guid actorId, string action, string entityType, Guid entityId, string? metadataJson = null)
    {
        WorkspaceId = workspaceId;
        ActorId = actorId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        MetadataJson = metadataJson;
    }
}
