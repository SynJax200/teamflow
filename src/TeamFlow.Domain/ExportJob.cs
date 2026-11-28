using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public class ExportJob : Entity, ITenantOwned
{
    public Guid WorkspaceId { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public ExportStatus Status { get; private set; } = ExportStatus.Queued;
    public DateTime? CompletedAt { get; private set; }
    public string? BlobKey { get; private set; }
    public string? Error { get; private set; }

    private ExportJob()
    {
    }

    public ExportJob(Guid workspaceId, Guid requestedByUserId)
    {
        if (workspaceId == Guid.Empty || requestedByUserId == Guid.Empty)
            throw new DomainException("Workspace and requesting user are required.");
        WorkspaceId = workspaceId;
        RequestedByUserId = requestedByUserId;
    }

    public void Start()
    {
        if (Status != ExportStatus.Queued)
            throw new DomainException("Only queued exports can start.");
        Status = ExportStatus.Processing;
    }

    public void Complete(string blobKey)
    {
        if (Status != ExportStatus.Processing)
            throw new DomainException("Only processing exports can complete.");
        if (string.IsNullOrWhiteSpace(blobKey))
            throw new DomainException("Export storage key is required.");
        BlobKey = blobKey;
        Status = ExportStatus.Completed;
        CompletedAt = DateTime.UtcNow;
    }

    public void Fail(string error)
    {
        if (Status is not (ExportStatus.Queued or ExportStatus.Processing))
            throw new DomainException("This export can no longer fail.");
        Error = string.IsNullOrWhiteSpace(error) ? "Unknown export failure." : error[..Math.Min(error.Length, 1000)];
        Status = ExportStatus.Failed;
        CompletedAt = DateTime.UtcNow;
    }
}
