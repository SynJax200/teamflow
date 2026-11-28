using TeamFlow.Domain;

namespace TeamFlow.Application.Abstractions;

public interface IMembershipService
{
    Task<WorkspaceRole?> ValidateAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken = default);
}
