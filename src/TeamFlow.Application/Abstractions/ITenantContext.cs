using TeamFlow.Domain;

namespace TeamFlow.Application.Abstractions;

public interface ITenantContext
{
    Guid? WorkspaceId { get; }
    WorkspaceRole? Role { get; }
    Guid? UserId { get; }
    void SetWorkspace(Guid workspaceId, Guid userId, WorkspaceRole role);
}
