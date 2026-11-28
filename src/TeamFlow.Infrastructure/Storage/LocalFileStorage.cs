using TeamFlow.Application.Abstractions;

namespace TeamFlow.Infrastructure.Storage;

public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _rootPath;

    public LocalFileStorage(string rootPath)
    {
        _rootPath = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(_rootPath);
    }

    public async Task<StoredFile> SaveAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var key = Path.Combine(DateTime.UtcNow.ToString("yyyy/MM"), $"{Guid.NewGuid():N}{extension}").Replace('\\', '/');
        var path = GetPath(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await content.CopyToAsync(target, cancellationToken);
        return new StoredFile(key, Path.GetFileName(fileName), contentType, target.Length);
    }

    public Task<Stream> OpenReadAsync(string blobKey, CancellationToken cancellationToken = default)
    {
        var path = GetPath(blobKey);
        if (!File.Exists(path))
            throw new FileNotFoundException("Stored file was not found.", blobKey);
        return Task.FromResult<Stream>(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
    }

    public Task DeleteAsync(string blobKey, CancellationToken cancellationToken = default)
    {
        File.Delete(GetPath(blobKey));
        return Task.CompletedTask;
    }

    private string GetPath(string blobKey)
    {
        var path = Path.GetFullPath(Path.Combine(_rootPath, blobKey));
        var rootWithSeparator = Path.TrimEndingDirectorySeparator(_rootPath) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!path.StartsWith(rootWithSeparator, comparison))
            throw new InvalidOperationException("Invalid storage key.");
        return path;
    }
}
