using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;
using TeamFlow.Infrastructure.Persistence;

namespace TeamFlow.Infrastructure.Storage;

public sealed class StoredFileContent
{
    private StoredFileContent()
    {
    }

    public StoredFileContent(string blobKey, byte[] content)
    {
        BlobKey = blobKey;
        Content = content;
    }

    public string BlobKey { get; private set; } = string.Empty;
    public byte[] Content { get; private set; } = [];
}

public sealed class PostgresFileStorage(TeamFlowDbContext db) : IFileStorage
{
    public async Task<StoredFile> SaveAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var key = Path.Combine(DateTime.UtcNow.ToString("yyyy/MM"), $"{Guid.NewGuid():N}{extension}").Replace('\\', '/');
        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        db.FileContents.Add(new StoredFileContent(key, buffer.ToArray()));
        await db.SaveChangesAsync(cancellationToken);
        return new StoredFile(key, Path.GetFileName(fileName), contentType, buffer.Length);
    }

    public async Task<Stream> OpenReadAsync(string blobKey, CancellationToken cancellationToken = default)
    {
        var content = await db.FileContents.AsNoTracking()
            .Where(x => x.BlobKey == blobKey)
            .Select(x => x.Content)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new FileNotFoundException("Stored file was not found.", blobKey);
        return new MemoryStream(content, writable: false);
    }

    public async Task DeleteAsync(string blobKey, CancellationToken cancellationToken = default) =>
        await db.FileContents.Where(x => x.BlobKey == blobKey).ExecuteDeleteAsync(cancellationToken);
}
