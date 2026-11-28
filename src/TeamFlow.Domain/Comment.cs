using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public class Comment : Entity, ITenantOwned
{
    public Guid WorkspaceId { get; private set; }
    public Guid TaskId { get; private set; }
    public Guid AuthorId { get; private set; }
    public string Body { get; private set; } = string.Empty;

    private Comment()
    {
    }

    public Comment(Guid workspaceId, Guid taskId, Guid authorId, string body)
    {
        if (workspaceId == Guid.Empty || taskId == Guid.Empty || authorId == Guid.Empty)
            throw new DomainException("Workspace, task and author are required.");
        if (string.IsNullOrWhiteSpace(body))
            throw new DomainException("Comment body is required.");
        if (body.Trim().Length > 4000)
            throw new DomainException("Comment cannot exceed 4000 characters.");

        WorkspaceId = workspaceId;
        TaskId = taskId;
        AuthorId = authorId;
        Body = body.Trim();
    }
}
