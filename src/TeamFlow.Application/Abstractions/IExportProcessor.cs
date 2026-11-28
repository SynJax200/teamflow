using TeamFlow.Domain;

namespace TeamFlow.Application.Abstractions;

public interface IExportProcessor
{
    Task ProcessAsync(Guid jobId, Guid workspaceId, Guid userId, Guid? projectId, CancellationToken cancellationToken = default);
}
