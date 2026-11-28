using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;
using TeamFlow.Domain;

namespace TeamFlow.Infrastructure.Persistence;

public sealed class MembershipService : IMembershipService
{
    private readonly TeamFlowDbContext _db;

    public MembershipService(TeamFlowDbContext db)
    {
        _db = db;
    }

    public async Task<WorkspaceRole?> ValidateAsync(Guid userId, Guid workspaceId, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty || workspaceId == Guid.Empty)
            return null;

        var membership = await _db.Memberships
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == userId && x.WorkspaceId == workspaceId, cancellationToken);

        return membership?.Status == MembershipStatus.Active ? membership.Role : null;
    }
}
