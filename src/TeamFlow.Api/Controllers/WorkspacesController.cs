using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TeamFlow.Api.Security;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Application.Features.Workspaces;
using TeamFlow.Contracts;

namespace TeamFlow.Api.Controllers;

[ApiController]
[Authorize]
public sealed class WorkspacesController : ControllerBase
{
    private readonly ISender _sender;
    private readonly ITenantContext _tenant;
    private readonly Uri _webBaseUrl;

    public WorkspacesController(ISender sender, ITenantContext tenant, IConfiguration configuration)
    {
        _sender = sender;
        _tenant = tenant;
        var configuredUrl = configuration["RENDER_EXTERNAL_URL"];
        if (string.IsNullOrWhiteSpace(configuredUrl))
            configuredUrl = configuration["Web:BaseUrl"] ?? "http://localhost:8080";
        if (!Uri.TryCreate(configuredUrl, UriKind.Absolute, out var webBaseUrl) ||
            (webBaseUrl.Scheme != Uri.UriSchemeHttp && webBaseUrl.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Web:BaseUrl must be an absolute HTTP(S) URL.");
        _webBaseUrl = webBaseUrl;
    }

    [HttpGet("api/workspaces")]
    public async Task<ActionResult<IReadOnlyList<WorkspaceDto>>> List(CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new ListWorkspacesQuery(), cancellationToken));

    [HttpPost("api/workspaces")]
    public async Task<ActionResult<WorkspaceDto>> Create(CreateWorkspaceRequest request, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new CreateWorkspaceCommand(request.Name, request.Slug), cancellationToken));

    [HttpGet("api/workspaces/{workspaceId:guid}/members")]
    [RequireWorkspace]
    public async Task<ActionResult<IReadOnlyList<MembershipDto>>> Members(Guid workspaceId, CancellationToken cancellationToken)
    {
        EnsureWorkspace(workspaceId);
        return Ok(await _sender.Send(new GetWorkspaceMembersQuery(workspaceId), cancellationToken));
    }

    [HttpPost("api/workspaces/{workspaceId:guid}/invitations")]
    [RequireWorkspace]
    public async Task<ActionResult<InvitationCreatedDto>> Invite(Guid workspaceId, InviteMemberRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace(workspaceId);
        return Ok(await _sender.Send(new InviteMemberCommand(workspaceId, request.Email, request.Role, _webBaseUrl), cancellationToken));
    }

    [HttpDelete("api/workspaces/{workspaceId:guid}/members/{userId:guid}")]
    [RequireWorkspace]
    public async Task<IActionResult> RemoveMember(Guid workspaceId, Guid userId, CancellationToken cancellationToken)
    {
        EnsureWorkspace(workspaceId);
        await _sender.Send(new RemoveMemberCommand(workspaceId, userId), cancellationToken);
        return NoContent();
    }

    [HttpPut("api/workspaces/{workspaceId:guid}/members/{userId:guid}/role")]
    [RequireWorkspace]
    public async Task<IActionResult> ChangeRole(Guid workspaceId, Guid userId, ChangeRoleRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace(workspaceId);
        await _sender.Send(new ChangeMemberRoleCommand(workspaceId, userId, request.Role), cancellationToken);
        return NoContent();
    }

    private void EnsureWorkspace(Guid workspaceId)
    {
        if (_tenant.WorkspaceId != workspaceId)
            throw new ForbiddenException("Workspace selector does not match the requested resource.");
    }
}

public sealed record ChangeRoleRequest(Domain.WorkspaceRole Role);
