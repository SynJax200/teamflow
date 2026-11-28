using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Api.Security;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Application.Features.Exports;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Persistence;

namespace TeamFlow.Api.Controllers;

[ApiController]
[Authorize]
[RequireWorkspace]
[Route("api/exports")]
public sealed class ExportsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly TeamFlowDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IFileStorage _storage;

    public ExportsController(ISender sender, TeamFlowDbContext db, ITenantContext tenant, IFileStorage storage)
    {
        _sender = sender;
        _db = db;
        _tenant = tenant;
        _storage = storage;
    }

    [HttpPost("tasks")]
    public async Task<ActionResult<ExportJobDto>> Create([FromBody] CreateExportRequest? request, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new CreateExportCommand(request?.ProjectId), cancellationToken));

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ExportJobDto>>> List(CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new ListExportsQuery(), cancellationToken));

    [HttpGet("{exportId:guid}/download")]
    public async Task<IActionResult> Download(Guid exportId, CancellationToken cancellationToken)
    {
        var (workspaceId, userId, _) = WorkspaceAuthorization.Require(_tenant);
        var job = await _db.ExportJobs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == exportId && x.WorkspaceId == workspaceId && x.RequestedByUserId == userId, cancellationToken)
            ?? throw new KeyNotFoundException("Export was not found.");
        if (job.Status != ExportStatus.Completed || string.IsNullOrWhiteSpace(job.BlobKey))
            throw new InvalidOperationException("Export is not ready for download.");
        var stream = await _storage.OpenReadAsync(job.BlobKey, cancellationToken);
        return File(stream, "text/csv", $"teamflow-tasks-{job.Id:N}.csv");
    }
}
