using MediatR;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Contracts;
using TeamFlow.Domain;

namespace TeamFlow.Application.Features.Workspaces;

public sealed record CreateWorkspaceCommand(string Name, string Slug) : IRequest<WorkspaceDto>;

public sealed class CreateWorkspaceCommandHandler : IRequestHandler<CreateWorkspaceCommand, WorkspaceDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public CreateWorkspaceCommandHandler(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task<WorkspaceDto> Handle(CreateWorkspaceCommand request, CancellationToken cancellationToken)
    {
        var userId = WorkspaceAuthorization.RequireUser(_currentUser);
        var exists = await _db.Workspaces.IgnoreQueryFilters().AnyAsync(x => x.Slug == request.Slug.Trim().ToLowerInvariant(), cancellationToken);
        if (exists)
            throw new InvalidOperationException("Workspace slug is already in use.");

        var workspace = new Workspace(request.Name, request.Slug);
        _db.Workspaces.Add(workspace);
        _db.Memberships.Add(new Membership(workspace.Id, userId, WorkspaceRole.Owner));
        _db.ActivityLogs.Add(new ActivityLog(workspace.Id, userId, "workspace.created", nameof(Workspace), workspace.Id));
        await _db.SaveChangesAsync(cancellationToken);
        return new WorkspaceDto(workspace.Id, workspace.Name, workspace.Slug, WorkspaceRole.Owner);
    }
}

public sealed record InviteMemberCommand(Guid WorkspaceId, string Email, WorkspaceRole Role, Uri WebBaseUrl) : IRequest<InvitationCreatedDto>;

public sealed class InviteMemberCommandHandler : IRequestHandler<InviteMemberCommand, InvitationCreatedDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly IUserDirectory _users;
    private readonly IEmailQueue _emailQueue;

    public InviteMemberCommandHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser, IUserDirectory users, IEmailQueue emailQueue)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
        _users = users;
        _emailQueue = emailQueue;
    }

    public async Task<InvitationCreatedDto> Handle(InviteMemberCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanAdmin(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        if (request.WorkspaceId != workspaceId)
            throw new ForbiddenException("Workspace mismatch.");

        var email = request.Email.Trim().ToLowerInvariant();
        var user = await _users.FindByEmailAsync(email, cancellationToken);
        if (user is not null && await _db.Memberships.IgnoreQueryFilters().AnyAsync(x => x.WorkspaceId == workspaceId && x.UserId == user.Id, cancellationToken))
            throw new InvalidOperationException("User is already a member of this workspace.");

        var workspace = await _db.Workspaces.IgnoreQueryFilters().SingleAsync(x => x.Id == workspaceId, cancellationToken);
        var token = TokenHasher.NewToken();
        var invitation = new Invitation(workspaceId, email, request.Role, TokenHasher.Hash(token), DateTime.UtcNow.AddDays(7));
        _db.Invitations.Add(invitation);
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "workspace.invitation_created", nameof(Invitation), invitation.Id, $"{{\"email\":\"{email}\"}}"));
        var acceptUrl = new Uri(request.WebBaseUrl, $"accept-invite?token={Uri.EscapeDataString(token)}");
        _emailQueue.Enqueue(new EmailMessage(
            email,
            $"Invitation to join {workspace.Name} on TeamFlow",
            $"You have been invited to join the {workspace.Name} workspace as {request.Role}.\n\nAccept the invitation: {acceptUrl}\n\nThis invitation expires at {invitation.ExpiresAt:O}."));
        await _db.SaveChangesAsync(cancellationToken);
        return new InvitationCreatedDto(invitation.Id, email, request.Role, invitation.ExpiresAt, token);
    }
}

public sealed record AcceptInviteCommand(string Token) : IRequest<WorkspaceDto>;

public sealed class AcceptInviteCommandHandler : IRequestHandler<AcceptInviteCommand, WorkspaceDto>
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IUserDirectory _users;

    public AcceptInviteCommandHandler(IAppDbContext db, ICurrentUser currentUser, IUserDirectory users)
    {
        _db = db;
        _currentUser = currentUser;
        _users = users;
    }

    public async Task<WorkspaceDto> Handle(AcceptInviteCommand request, CancellationToken cancellationToken)
    {
        var userId = WorkspaceAuthorization.RequireUser(_currentUser);
        var user = await _users.FindByIdAsync(userId, cancellationToken) ?? throw new UnauthorizedAccessException("User was not found.");
        var invitation = await _db.Invitations.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.TokenHash == TokenHasher.Hash(request.Token), cancellationToken)
            ?? throw new InvalidOperationException("Invitation was not found.");
        if (!string.Equals(user.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Invitation belongs to another email address.");
        invitation.Accept();

        var membership = await _db.Memberships.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.WorkspaceId == invitation.WorkspaceId && x.UserId == userId, cancellationToken);
        if (membership is null)
            _db.Memberships.Add(new Membership(invitation.WorkspaceId, userId, invitation.Role));
        else
        {
            membership.Activate();
            membership.ChangeRole(invitation.Role);
        }

        var workspace = await _db.Workspaces.IgnoreQueryFilters().SingleAsync(x => x.Id == invitation.WorkspaceId, cancellationToken);
        _db.ActivityLogs.Add(new ActivityLog(workspace.Id, userId, "workspace.member_joined", nameof(Membership), userId));
        await _db.SaveChangesAsync(cancellationToken);
        return new WorkspaceDto(workspace.Id, workspace.Name, workspace.Slug, invitation.Role);
    }
}

public sealed record RemoveMemberCommand(Guid WorkspaceId, Guid UserId) : IRequest;

public sealed class RemoveMemberCommandHandler : IRequestHandler<RemoveMemberCommand>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;

    public RemoveMemberCommandHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
    }

    public async Task Handle(RemoveMemberCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanAdmin(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        if (request.WorkspaceId != workspaceId)
            throw new ForbiddenException("Workspace mismatch.");

        var membership = await _db.Memberships.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.WorkspaceId == workspaceId && x.UserId == request.UserId, cancellationToken)
            ?? throw new KeyNotFoundException("Membership was not found.");
        if (membership.Role == WorkspaceRole.Owner)
            throw new InvalidOperationException("Workspace owner cannot be removed.");
        membership.Remove();
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "workspace.member_removed", nameof(Membership), request.UserId));
        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed record ChangeMemberRoleCommand(Guid WorkspaceId, Guid UserId, WorkspaceRole Role) : IRequest;

public sealed class ChangeMemberRoleCommandHandler : IRequestHandler<ChangeMemberRoleCommand>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public ChangeMemberRoleCommandHandler(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task Handle(ChangeMemberRoleCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanAdmin(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        if (request.WorkspaceId != workspaceId)
            throw new ForbiddenException("Workspace mismatch.");

        var membership = await _db.Memberships.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.WorkspaceId == workspaceId && x.UserId == request.UserId, cancellationToken)
            ?? throw new KeyNotFoundException("Membership was not found.");
        if (membership.Role == WorkspaceRole.Owner || request.Role == WorkspaceRole.Owner)
            throw new InvalidOperationException("Owner role changes require a separate ownership transfer flow.");
        membership.ChangeRole(request.Role);
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "workspace.member_role_changed", nameof(Membership), request.UserId, $"{{\"role\":\"{request.Role}\"}}"));
        await _db.SaveChangesAsync(cancellationToken);
    }
}
