using System.Text;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Persistence;

namespace TeamFlow.Infrastructure.Exports;

public sealed class ExportProcessor : IExportProcessor
{
    private readonly TeamFlowDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IMembershipService _memberships;
    private readonly IFileStorage _storage;
    private readonly INotificationService _notifications;

    public ExportProcessor(
        TeamFlowDbContext db,
        ITenantContext tenant,
        IMembershipService memberships,
        IFileStorage storage,
        INotificationService notifications)
    {
        _db = db;
        _tenant = tenant;
        _memberships = memberships;
        _storage = storage;
        _notifications = notifications;
    }

    public async Task ProcessAsync(Guid jobId, Guid workspaceId, Guid userId, Guid? projectId, CancellationToken cancellationToken)
    {
        var currentRole = await _memberships.ValidateAsync(userId, workspaceId, cancellationToken);
        if (currentRole is null)
        {
            await FailWithoutTenantAsync(jobId, "Workspace membership is no longer active.", cancellationToken);
            return;
        }

        _tenant.SetWorkspace(workspaceId, userId, currentRole.Value);
        var job = await _db.ExportJobs.SingleOrDefaultAsync(x => x.Id == jobId && x.WorkspaceId == workspaceId && x.RequestedByUserId == userId, cancellationToken)
            ?? throw new InvalidOperationException("Export job was not found.");
        job.Start();
        await _db.SaveChangesAsync(cancellationToken);

        try
        {
            var query = _db.Tasks.Where(x => x.WorkspaceId == workspaceId);
            if (projectId.HasValue)
                query = query.Where(x => x.ProjectId == projectId.Value);
            var tasks = await query.OrderBy(x => x.ProjectId).ThenBy(x => x.Position).ToListAsync(cancellationToken);
            var csv = CsvExportBuilder.Build(tasks);
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
            var stored = await _storage.SaveAsync(stream, $"teamflow-tasks-{jobId:N}.csv", "text/csv", cancellationToken);
            job.Complete(stored.BlobKey);
            var notification = new Notification(workspaceId, userId, "export.completed", "Your task export is ready.", "/exports");
            _db.Notifications.Add(notification);
            await _db.SaveChangesAsync(cancellationToken);
            await _notifications.SendToUserAsync(userId, "Notification", new NotificationDto(notification.Id, notification.Type, notification.Message, notification.Link, notification.CreatedAt, notification.ReadAt), cancellationToken);
        }
        catch (Exception exception)
        {
            job.Fail(exception.Message);
            var notification = new Notification(workspaceId, userId, "export.failed", "Your task export failed. Please try again.", "/exports");
            _db.Notifications.Add(notification);
            await _db.SaveChangesAsync(cancellationToken);
            await _notifications.SendToUserAsync(userId, "Notification", new NotificationDto(notification.Id, notification.Type, notification.Message, notification.Link, notification.CreatedAt, notification.ReadAt), cancellationToken);
            throw;
        }
    }

    private async Task FailWithoutTenantAsync(Guid jobId, string error, CancellationToken cancellationToken)
    {
        var job = await _db.ExportJobs.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        if (job is not null && job.Status is ExportStatus.Queued or ExportStatus.Processing)
        {
            job.Fail(error);
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

}
