using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using TeamFlow.Application.Abstractions;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Exports;
using TeamFlow.Infrastructure.Identity;
using TeamFlow.Infrastructure.Persistence;
using TaskPriority = TeamFlow.Domain.TaskPriority;

namespace TeamFlow.IntegrationTests;

[Collection(ApiFixture.Name)]
public sealed class AttachmentAndExportTests(ApiFixture fixture)
{
    [Fact]
    public async Task Private_attachment_is_available_to_members_but_not_other_tenants()
    {
        var task = await CreateTaskAsync("=1+1");
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("private attachment content"));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/plain");
        form.Add(file, "file", "private.txt");
        var upload = await fixture.SendAsync(HttpMethod.Post, $"api/tasks/{task.Id}/attachments", "alice@teamflow.dev", fixture.AcmeWorkspaceId, form);
        upload.StatusCode.Should().Be(HttpStatusCode.OK);
        var attachment = await fixture.ReadAsync<AttachmentDto>(upload);

        var memberDownload = await fixture.SendAsync(HttpMethod.Get, $"api/attachments/{attachment!.Id}/download", "bob@teamflow.dev", fixture.AcmeWorkspaceId);
        memberDownload.StatusCode.Should().Be(HttpStatusCode.OK);
        (await memberDownload.Content.ReadAsStringAsync()).Should().Be("private attachment content");

        var outsider = await fixture.SendAsync(HttpMethod.Get, $"api/attachments/{attachment.Id}/download", "charlie@teamflow.dev", fixture.AcmeWorkspaceId);
        outsider.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Export_completes_and_neutralizes_csv_formulas()
    {
        await CreateTaskAsync("=HYPERLINK(\"https://example.com\")");
        var create = await fixture.SendAsync(HttpMethod.Post, "api/exports/tasks", "alice@teamflow.dev", fixture.AcmeWorkspaceId, new CreateExportRequest(fixture.AcmeProjectId));
        create.StatusCode.Should().Be(HttpStatusCode.OK);
        var job = await fixture.ReadAsync<ExportJobDto>(create);

        ExportJobDto? completed = null;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var list = await fixture.SendAsync(HttpMethod.Get, "api/exports", "alice@teamflow.dev", fixture.AcmeWorkspaceId);
            var jobs = await fixture.ReadAsync<IReadOnlyList<ExportJobDto>>(list);
            completed = jobs!.SingleOrDefault(x => x.Id == job!.Id);
            if (completed?.Status == ExportStatus.Completed)
                break;
            await Task.Delay(50);
        }
        completed!.Status.Should().Be(ExportStatus.Completed);

        var download = await fixture.SendAsync(HttpMethod.Get, $"api/exports/{job!.Id}/download", "alice@teamflow.dev", fixture.AcmeWorkspaceId);
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        var csv = await download.Content.ReadAsStringAsync();
        csv.Should().Contain("\"'=HYPERLINK");

        var otherUser = await fixture.SendAsync(HttpMethod.Get, $"api/exports/{job.Id}/download", "bob@teamflow.dev", fixture.AcmeWorkspaceId);
        otherUser.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Export_failure_is_visible_and_a_new_export_can_succeed()
    {
        Guid jobId;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var alice = await users.FindByEmailAsync("alice@teamflow.dev");
            var job = new ExportJob(fixture.AcmeWorkspaceId, alice!.Id);
            db.ExportJobs.Add(job);
            await db.SaveChangesAsync();
            jobId = job.Id;
            var processor = new ExportProcessor(
                db,
                tenant,
                scope.ServiceProvider.GetRequiredService<IMembershipService>(),
                new FailingFileStorage(),
                scope.ServiceProvider.GetRequiredService<INotificationService>());

            var action = () => processor.ProcessAsync(job.Id, fixture.AcmeWorkspaceId, alice.Id, null, CancellationToken.None);

            await action.Should().ThrowAsync<InvalidOperationException>().WithMessage("Injected storage failure");
        }

        var list = await fixture.SendAsync(HttpMethod.Get, "api/exports", "alice@teamflow.dev", fixture.AcmeWorkspaceId);
        var jobs = (await fixture.ReadAsync<IReadOnlyList<ExportJobDto>>(list))!;
        jobs.Single(x => x.Id == jobId).Status.Should().Be(ExportStatus.Failed);
        jobs.Single(x => x.Id == jobId).Error.Should().Be("Injected storage failure");

        var retry = await fixture.SendAsync(HttpMethod.Post, "api/exports/tasks", "alice@teamflow.dev", fixture.AcmeWorkspaceId, new CreateExportRequest(fixture.AcmeProjectId));
        retry.StatusCode.Should().Be(HttpStatusCode.OK);
        var retryJob = await fixture.ReadAsync<ExportJobDto>(retry);
        ExportJobDto? completed = null;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var retryList = await fixture.SendAsync(HttpMethod.Get, "api/exports", "alice@teamflow.dev", fixture.AcmeWorkspaceId);
            var retryJobs = await fixture.ReadAsync<IReadOnlyList<ExportJobDto>>(retryList);
            completed = retryJobs!.SingleOrDefault(x => x.Id == retryJob!.Id);
            if (completed?.Status == ExportStatus.Completed)
                break;
            await Task.Delay(50);
        }
        completed!.Status.Should().Be(ExportStatus.Completed);
    }

    private sealed class FailingFileStorage : IFileStorage
    {
        public Task<StoredFile> SaveAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected storage failure");

        public Task<Stream> OpenReadAsync(string blobKey, CancellationToken cancellationToken = default) =>
            throw new FileNotFoundException();

        public Task DeleteAsync(string blobKey, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private async Task<TaskDto> CreateTaskAsync(string title)
    {
        var response = await fixture.SendAsync(
            HttpMethod.Post,
            $"api/projects/{fixture.AcmeProjectId}/tasks",
            "alice@teamflow.dev",
            fixture.AcmeWorkspaceId,
            new CreateTaskRequest($"{title} {Guid.NewGuid():N}", "CSV and attachment test", TaskPriority.Medium, null));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await fixture.ReadAsync<TaskDto>(response))!;
    }
}
