using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TeamFlow.Api.Security;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Application.Features.Projects;
using TeamFlow.Contracts;

namespace TeamFlow.Api.Controllers;

[ApiController]
[Authorize]
[RequireWorkspace]
public sealed class ProjectsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly ITenantContext _tenant;

    public ProjectsController(ISender sender, ITenantContext tenant)
    {
        _sender = sender;
        _tenant = tenant;
    }

    [HttpGet("api/workspaces/{workspaceId:guid}/projects")]
    public async Task<ActionResult<IReadOnlyList<ProjectDto>>> List(Guid workspaceId, CancellationToken cancellationToken)
    {
        EnsureWorkspace(workspaceId);
        return Ok(await _sender.Send(new ListProjectsQuery(), cancellationToken));
    }

    [HttpPost("api/projects")]
    public async Task<ActionResult<ProjectDto>> Create(CreateProjectRequest request, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new CreateProjectCommand(request.Name, request.Description), cancellationToken));

    [HttpPut("api/projects/{projectId:guid}")]
    public async Task<ActionResult<ProjectDto>> Update(Guid projectId, UpdateProjectRequest request, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new UpdateProjectCommand(projectId, request.Name, request.Description), cancellationToken));

    [HttpGet("api/projects/{projectId:guid}/board")]
    public async Task<ActionResult<BoardDto>> Board(Guid projectId, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new GetBoardQuery(projectId), cancellationToken));

    [HttpPost("api/projects/{projectId:guid}/archive")]
    public async Task<IActionResult> Archive(Guid projectId, CancellationToken cancellationToken)
    {
        await _sender.Send(new ArchiveProjectCommand(projectId), cancellationToken);
        return NoContent();
    }

    private void EnsureWorkspace(Guid workspaceId)
    {
        if (_tenant.WorkspaceId != workspaceId)
            throw new ForbiddenException("Workspace selector does not match the requested resource.");
    }
}
