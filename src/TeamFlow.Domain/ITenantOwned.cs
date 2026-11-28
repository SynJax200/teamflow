namespace TeamFlow.Domain;

public interface ITenantOwned
{
    Guid WorkspaceId { get; }
}
