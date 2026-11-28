using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using TeamFlow.Application.Abstractions;

namespace TeamFlow.Infrastructure.Storage;

public sealed class AzureBlobFileStorage : IFileStorage
{
    private readonly BlobContainerClient _container;

    public AzureBlobFileStorage(string connectionString, string containerName)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("FileStorage:ConnectionString is required for Azure Blob storage.");
        if (string.IsNullOrWhiteSpace(containerName))
            throw new InvalidOperationException("FileStorage:ContainerName is required for Azure Blob storage.");

        _container = new BlobServiceClient(connectionString).GetBlobContainerClient(containerName);
    }

    public async Task<StoredFile> SaveAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken = default)
    {
        var key = Path.Combine(DateTime.UtcNow.ToString("yyyy/MM"), $"{Guid.NewGuid():N}{Path.GetExtension(fileName).ToLowerInvariant()}").Replace('\\', '/');
        var blob = _container.GetBlobClient(key);
        await blob.UploadAsync(content, new BlobUploadOptions
        {
            HttpHeaders = new Azure.Storage.Blobs.Models.BlobHttpHeaders { ContentType = contentType }
        }, cancellationToken);
        return new StoredFile(key, Path.GetFileName(fileName), contentType, content.Length);
    }

    public Task<Stream> OpenReadAsync(string blobKey, CancellationToken cancellationToken = default) =>
        _container.GetBlobClient(blobKey).OpenReadAsync(new BlobOpenReadOptions(allowModifications: false), cancellationToken);

    public async Task DeleteAsync(string blobKey, CancellationToken cancellationToken = default) =>
        await _container.GetBlobClient(blobKey).DeleteIfExistsAsync(cancellationToken: cancellationToken);
}
