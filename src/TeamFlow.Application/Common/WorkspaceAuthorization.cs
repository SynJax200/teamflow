using TeamFlow.Application.Abstractions;
using TeamFlow.Domain;

namespace TeamFlow.Application.Common;

public static class WorkspaceAuthorization
{
    public static Guid RequireUser(ICurrentUser user)
    {
        if (!user.IsAuthenticated || !user.UserId.HasValue)
            throw new UnauthorizedAccessException("Authentication is required.");
        return user.UserId.Value;
    }

    public static (Guid WorkspaceId, Guid UserId, WorkspaceRole Role) Require(ITenantContext context)
    {
        if (!context.WorkspaceId.HasValue || !context.UserId.HasValue || !context.Role.HasValue)
            throw new InvalidOperationException("An active workspace context is required.");
        return (context.WorkspaceId.Value, context.UserId.Value, context.Role.Value);
    }

    public static void EnsureCanWrite(ITenantContext context)
    {
        var (_, _, role) = Require(context);
        if (role == WorkspaceRole.ReadOnly)
            throw new ForbiddenException("Read-only members cannot modify workspace data.");
    }

    public static void EnsureCanAdmin(ITenantContext context)
    {
        var (_, _, role) = Require(context);
        if (role is not (WorkspaceRole.Admin or WorkspaceRole.Owner))
            throw new ForbiddenException("Workspace administrator permission is required.");
    }
}
