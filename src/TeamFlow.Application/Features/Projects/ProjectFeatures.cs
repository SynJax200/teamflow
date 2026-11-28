using MediatR;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Contracts;
using TeamFlow.Domain;

namespace TeamFlow.Application.Features.Projects;

public sealed record CreateProjectCommand(string Name, string Description) : IRequest<ProjectDto>;

public sealed class CreateProjectCommandHandler : IRequestHandler<CreateProjectCommand, ProjectDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public CreateProjectCommandHandler(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<ProjectDto> Handle(CreateProjectCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanWrite(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        var project = new Project(workspaceId, request.Name, request.Description);
        _db.Projects.Add(project);
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "project.created", nameof(Project), project.Id));
        await _db.SaveChangesAsync(cancellationToken);
        return new ProjectDto(project.Id, project.Name, project.Description, project.Status, project.CreatedAt, 0);
    }
}

public sealed record ListProjectsQuery : IRequest<IReadOnlyList<ProjectDto>>;

public sealed class ListProjectsQueryHandler : IRequestHandler<ListProjectsQuery, IReadOnlyList<ProjectDto>>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public ListProjectsQueryHandler(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<IReadOnlyList<ProjectDto>> Handle(ListProjectsQuery request, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(_tenant);
        var projects = await _db.Projects.AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.Status == ProjectStatus.Active)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        var counts = await _db.Tasks.AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId)
            .GroupBy(x => x.ProjectId)
            .Select(x => new { ProjectId = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.ProjectId, x => x.Count, cancellationToken);
        return projects.Select(x => new ProjectDto(x.Id, x.Name, x.Description, x.Status, x.CreatedAt, counts.GetValueOrDefault(x.Id))).ToList();
    }
}

public sealed record GetBoardQuery(Guid ProjectId) : IRequest<BoardDto>;

public sealed class GetBoardQueryHandler : IRequestHandler<GetBoardQuery, BoardDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IUserDirectory _users;

    public GetBoardQueryHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users)
    {
        _db = db;
        _tenant = tenant;
        _users = users;
    }

    public async Task<BoardDto> Handle(GetBoardQuery request, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(_tenant);
        var project = await _db.Projects.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.ProjectId && x.WorkspaceId == workspaceId, cancellationToken)
            ?? throw new KeyNotFoundException("Project was not found.");
        var tasks = await _db.Tasks.AsNoTracking()
            .Where(x => x.ProjectId == project.Id && x.WorkspaceId == workspaceId)
            .OrderBy(x => x.Position)
            .ToListAsync(cancellationToken);
        var assignees = (await _users.GetByIdsAsync(tasks.Where(x => x.AssigneeId.HasValue).Select(x => x.AssigneeId!.Value).Distinct().ToList(), cancellationToken))
            .ToDictionary(x => x.Id);
        return Mapping.ToBoardDto(project, tasks, assignees);
    }
}

public sealed record UpdateProjectCommand(Guid ProjectId, string Name, string Description) : IRequest<ProjectDto>;

public sealed class UpdateProjectCommandHandler : IRequestHandler<UpdateProjectCommand, ProjectDto>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public UpdateProjectCommandHandler(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<ProjectDto> Handle(UpdateProjectCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanWrite(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        var project = await _db.Projects.SingleOrDefaultAsync(x => x.Id == request.ProjectId && x.WorkspaceId == workspaceId, cancellationToken)
            ?? throw new KeyNotFoundException("Project was not found.");
        project.Update(request.Name, request.Description);
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "project.updated", nameof(Project), project.Id));
        await _db.SaveChangesAsync(cancellationToken);
        var count = await _db.Tasks.CountAsync(x => x.ProjectId == project.Id && x.WorkspaceId == workspaceId, cancellationToken);
        return new ProjectDto(project.Id, project.Name, project.Description, project.Status, project.CreatedAt, count);
    }
}

public sealed record ArchiveProjectCommand(Guid ProjectId) : IRequest;

public sealed class ArchiveProjectCommandHandler : IRequestHandler<ArchiveProjectCommand>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;

    public ArchiveProjectCommandHandler(IAppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task Handle(ArchiveProjectCommand request, CancellationToken cancellationToken)
    {
        WorkspaceAuthorization.EnsureCanAdmin(_tenant);
        var (workspaceId, actorId, _) = WorkspaceAuthorization.Require(_tenant);
        var project = await _db.Projects.SingleOrDefaultAsync(x => x.Id == request.ProjectId && x.WorkspaceId == workspaceId, cancellationToken)
            ?? throw new KeyNotFoundException("Project was not found.");
        project.Archive();
        _db.ActivityLogs.Add(new ActivityLog(workspaceId, actorId, "project.archived", nameof(Project), project.Id));
        await _db.SaveChangesAsync(cancellationToken);
    }
}
