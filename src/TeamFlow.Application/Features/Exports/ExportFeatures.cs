using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Contracts;
using TeamFlow.Domain;

namespace TeamFlow.Application.Features.Exports;

public sealed record CreateExportCommand(Guid? ProjectId) : IRequest<ExportJobDto>;

public sealed class CreateExportCommandHandler : IRequestHandler<CreateExportCommand, ExportJobDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly IBackgroundTaskQueue _queue;

    public CreateExportCommandHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser, IBackgroundTaskQueue queue)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
        _queue = queue;
    }

    public async Task<ExportJobDto> Handle(CreateExportCommand request, CancellationToken cancellationToken)
    {
        var (workspaceId, userId, _) = WorkspaceAuthorization.Require(_tenant);
        if (request.ProjectId.HasValue && !await _db.Projects.AnyAsync(x => x.Id == request.ProjectId.Value && x.WorkspaceId == workspaceId, cancellationToken))
            throw new KeyNotFoundException("Project was not found.");

        var job = new ExportJob(workspaceId, userId);
        _db.ExportJobs.Add(job);
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, userId, "export.queued", nameof(ExportJob), job.Id));
        await _db.SaveChangesAsync(cancellationToken);
        await _queue.QueueAsync(async (services, token) =>
        {
            var processor = services.GetRequiredService<IExportProcessor>();
            await processor.ProcessAsync(job.Id, workspaceId, userId, request.ProjectId, token);
        }, cancellationToken);
        return new ExportJobDto(job.Id, job.Status, job.CreatedAt, job.CompletedAt, job.Error);
    }
}

public sealed record ListExportsQuery : IRequest<IReadOnlyList<ExportJobDto>>;

public sealed class ListExportsQueryHandler : IRequestHandler<ListExportsQuery, IReadOnlyList<ExportJobDto>>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;

    public ListExportsQueryHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<ExportJobDto>> Handle(ListExportsQuery request, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(_tenant);
        var userId = WorkspaceAuthorization.RequireUser(_currentUser);
        return await _db.ExportJobs.AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.RequestedByUserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new ExportJobDto(x.Id, x.Status, x.CreatedAt, x.CompletedAt, x.Error))
            .ToListAsync(cancellationToken);
    }
}
