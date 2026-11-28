using TeamFlow.Domain;

namespace TeamFlow.Application.Abstractions;

public sealed class TenantContext : ITenantContext
{
    public Guid? WorkspaceId { get; private set; }
    public WorkspaceRole? Role { get; private set; }
    public Guid? UserId { get; private set; }

    public void SetWorkspace(Guid workspaceId, Guid userId, WorkspaceRole role)
    {
        if (WorkspaceId.HasValue)
            throw new InvalidOperationException("Tenant context is already initialized for this request.");
        WorkspaceId = workspaceId;
        UserId = userId;
        Role = role;
    }
}
