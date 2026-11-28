using TeamFlow.Domain;

namespace TeamFlow.Contracts;

public sealed record WorkspaceDto(Guid Id, string Name, string Slug, WorkspaceRole Role);
public sealed record CreateWorkspaceRequest(string Name, string Slug);
public sealed record MembershipDto(Guid UserId, string Email, string DisplayName, WorkspaceRole Role, MembershipStatus Status);
public sealed record InviteMemberRequest(string Email, WorkspaceRole Role);
public sealed record AcceptInviteRequest(string Token);
public sealed record InvitationCreatedDto(Guid Id, string Email, WorkspaceRole Role, DateTime ExpiresAt, string Token);
