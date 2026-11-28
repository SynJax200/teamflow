namespace TeamFlow.Application.Abstractions;

public sealed record StoredFile(string BlobKey, string FileName, string ContentType, long Size);

public interface IFileStorage
{
    Task<StoredFile> SaveAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken = default);
    Task<Stream> OpenReadAsync(string blobKey, CancellationToken cancellationToken = default);
    Task DeleteAsync(string blobKey, CancellationToken cancellationToken = default);
}
