using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public class Attachment : Entity, ITenantOwned
{
    public Guid WorkspaceId { get; private set; }
    public Guid TaskId { get; private set; }
    public string BlobKey { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    public long Size { get; private set; }
    public string ContentType { get; private set; } = string.Empty;

    private Attachment()
    {
    }

    public Attachment(Guid workspaceId, Guid taskId, string blobKey, string fileName, long size, string contentType)
    {
        if (workspaceId == Guid.Empty || taskId == Guid.Empty)
            throw new DomainException("Workspace and task are required.");
        if (string.IsNullOrWhiteSpace(blobKey) || string.IsNullOrWhiteSpace(fileName))
            throw new DomainException("Attachment storage key and file name are required.");
        if (size <= 0)
            throw new DomainException("Attachment size must be positive.");

        WorkspaceId = workspaceId;
        TaskId = taskId;
        BlobKey = blobKey;
        FileName = Path.GetFileName(fileName);
        Size = size;
        ContentType = contentType;
    }

}
