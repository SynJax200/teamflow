using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TeamFlow.Infrastructure.Persistence;
using TeamFlow.Infrastructure.Storage;

namespace TeamFlow.IntegrationTests;

[Collection(ApiFixture.Name)]
public sealed class PostgresPersistenceTests(ApiFixture fixture)
{
    [Fact]
    public async Task Stored_files_survive_new_database_scopes()
    {
        string blobKey;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
            var storage = new PostgresFileStorage(db);
            using var content = new MemoryStream(Encoding.UTF8.GetBytes("persistent attachment"));
            var stored = await storage.SaveAsync(content, "persistent.txt", "text/plain");
            blobKey = stored.BlobKey;
        }

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
            var storage = new PostgresFileStorage(db);
            await using var content = await storage.OpenReadAsync(blobKey);
            using var reader = new StreamReader(content);
            (await reader.ReadToEndAsync()).Should().Be("persistent attachment");
            await storage.DeleteAsync(blobKey);
        }

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
            var storage = new PostgresFileStorage(db);
            var action = () => storage.OpenReadAsync(blobKey);
            await action.Should().ThrowAsync<FileNotFoundException>();
        }
    }

    [Fact]
    public async Task Data_protection_keys_are_persisted_in_postgres()
    {
        var protector = fixture.Factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("postgres-persistence-test");
        protector.Unprotect(protector.Protect("session payload")).Should().Be("session payload");

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
        (await db.DataProtectionKeys.AnyAsync()).Should().BeTrue();
    }
}
