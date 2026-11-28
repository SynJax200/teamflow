using System.Text;
using FluentAssertions;
using TeamFlow.Infrastructure.Storage;

namespace TeamFlow.UnitTests;

public sealed class FileStorageTests
{
    [Fact]
    public async Task Local_storage_uses_generated_names_and_round_trips_content()
    {
        var parent = Path.Combine(Path.GetTempPath(), $"teamflow-storage-{Guid.NewGuid():N}");
        var root = Path.Combine(parent, "private");
        try
        {
            var storage = new LocalFileStorage(root);
            await using var content = new MemoryStream(Encoding.UTF8.GetBytes("private content"));
            var stored = await storage.SaveAsync(content, "customer-secret.txt", "text/plain");

            stored.BlobKey.Should().NotContain("customer-secret");
            stored.BlobKey.Should().EndWith(".txt");
            stored.Size.Should().Be(15);
            await using var downloaded = await storage.OpenReadAsync(stored.BlobKey);
            using var reader = new StreamReader(downloaded);
            (await reader.ReadToEndAsync()).Should().Be("private content");
        }
        finally
        {
            if (Directory.Exists(parent))
                Directory.Delete(parent, recursive: true);
        }
    }

    [Fact]
    public async Task Local_storage_rejects_keys_that_escape_to_a_similarly_prefixed_directory()
    {
        var parent = Path.Combine(Path.GetTempPath(), $"teamflow-storage-{Guid.NewGuid():N}");
        var root = Path.Combine(parent, "private");
        try
        {
            var storage = new LocalFileStorage(root);
            var escapingKey = $"../{Path.GetFileName(root)}-outside/secret.txt";

            var action = () => storage.OpenReadAsync(escapingKey);

            await action.Should().ThrowAsync<InvalidOperationException>().WithMessage("Invalid storage key.");
        }
        finally
        {
            if (Directory.Exists(parent))
                Directory.Delete(parent, recursive: true);
        }
    }

    [Theory]
    [InlineData("", "private")]
    [InlineData("UseDevelopmentStorage=true", "")]
    public void Azure_storage_requires_connection_and_container_configuration(string connectionString, string containerName)
    {
        var action = () => new AzureBlobFileStorage(connectionString, containerName);

        action.Should().Throw<InvalidOperationException>();
    }
}
