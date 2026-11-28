using MediatR;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Contracts;
using TeamFlow.Domain;

namespace TeamFlow.Application.Features.Workspaces;

public sealed record ListWorkspacesQuery : IRequest<IReadOnlyList<WorkspaceDto>>;

public sealed class ListWorkspacesQueryHandler : IRequestHandler<ListWorkspacesQuery, IReadOnlyList<WorkspaceDto>>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public ListWorkspacesQueryHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<WorkspaceDto>> Handle(ListWorkspacesQuery request, CancellationToken cancellationToken)
    {
        var userId = WorkspaceAuthorization.RequireUser(_currentUser);
        var memberships = await _db.Memberships.AsNoTracking()
            .Where(x => x.UserId == userId && x.Status == MembershipStatus.Active)
            .ToListAsync(cancellationToken);
        var workspaceIds = memberships.Select(x => x.WorkspaceId).ToList();
        var workspaces = await _db.Workspaces.AsNoTracking()
            .Where(x => workspaceIds.Contains(x.Id))
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);
        var roles = memberships.ToDictionary(x => x.WorkspaceId, x => x.Role);
        return workspaces.Select(x => new WorkspaceDto(x.Id, x.Name, x.Slug, roles[x.Id])).ToList();
    }
}

public sealed record GetWorkspaceMembersQuery(Guid WorkspaceId) : IRequest<IReadOnlyList<MembershipDto>>;

public sealed class GetWorkspaceMembersQueryHandler : IRequestHandler<GetWorkspaceMembersQuery, IReadOnlyList<MembershipDto>>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IUserDirectory _users;

    public GetWorkspaceMembersQueryHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users)
    {
        _db = db;
        _tenant = tenant;
        _users = users;
    }

    public async Task<IReadOnlyList<MembershipDto>> Handle(GetWorkspaceMembersQuery request, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(_tenant);
        if (request.WorkspaceId != workspaceId)
            throw new ForbiddenException("Workspace mismatch.");

        var memberships = await _db.Memberships.AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.Status == MembershipStatus.Active)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        var users = (await _users.GetByIdsAsync(memberships.Select(x => x.UserId).ToList(), cancellationToken))
            .ToDictionary(x => x.Id);
        return memberships.Select(x =>
        {
            var user = users[x.UserId];
            return new MembershipDto(x.UserId, user.Email, user.DisplayName, x.Role, x.Status);
        }).ToList();
    }
}
