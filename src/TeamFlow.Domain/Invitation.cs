using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public class Invitation : Entity, ITenantOwned
{
    public Guid WorkspaceId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public WorkspaceRole Role { get; private set; }
    public InvitationStatus Status { get; private set; } = InvitationStatus.Pending;
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAt { get; private set; }

    private Invitation()
    {
    }

    public Invitation(Guid workspaceId, string email, WorkspaceRole role, string tokenHash, DateTime expiresAt)
    {
        if (workspaceId == Guid.Empty)
            throw new DomainException("Workspace is required.");
        if (string.IsNullOrWhiteSpace(email))
            throw new DomainException("Invitation email is required.");
        if (!Enum.IsDefined(role) || role == WorkspaceRole.Owner)
            throw new DomainException("Invalid invitation role.");
        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new DomainException("Invitation token hash is required.");

        WorkspaceId = workspaceId;
        Email = email.Trim().ToLowerInvariant();
        Role = role;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
    }

    public bool CanAccept(DateTime now) => Status == InvitationStatus.Pending && ExpiresAt > now;

    public void Accept()
    {
        if (!CanAccept(DateTime.UtcNow))
            throw new DomainException("Invitation is no longer valid.");
        Status = InvitationStatus.Accepted;
    }

    public void Revoke() => Status = InvitationStatus.Revoked;
    public void Expire() => Status = InvitationStatus.Expired;
}
