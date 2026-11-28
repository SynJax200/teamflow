using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public class Membership : Entity, ITenantOwned
{
    public Guid WorkspaceId { get; private set; }
    public Guid UserId { get; private set; }
    public WorkspaceRole Role { get; private set; }
    public MembershipStatus Status { get; private set; }

    private Membership()
    {
    }

    public Membership(Guid workspaceId, Guid userId, WorkspaceRole role)
    {
        if (workspaceId == Guid.Empty || userId == Guid.Empty)
            throw new DomainException("Workspace and user are required.");
        if (!Enum.IsDefined(role))
            throw new DomainException("Unknown workspace role.");

        WorkspaceId = workspaceId;
        UserId = userId;
        Role = role;
        Status = MembershipStatus.Active;
    }

    public void ChangeRole(WorkspaceRole role)
    {
        if (!Enum.IsDefined(role))
            throw new DomainException("Unknown workspace role.");
        Role = role;
    }

    public void Suspend() => Status = MembershipStatus.Suspended;
    public void Activate() => Status = MembershipStatus.Active;
    public void Remove() => Status = MembershipStatus.Removed;
}
