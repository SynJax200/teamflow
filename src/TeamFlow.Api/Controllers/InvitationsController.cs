using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TeamFlow.Application.Features.Workspaces;
using TeamFlow.Contracts;

namespace TeamFlow.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/invitations")]
public sealed class InvitationsController : ControllerBase
{
    private readonly ISender _sender;

    public InvitationsController(ISender sender)
    {
        _sender = sender;
    }

    [HttpPost("accept")]
    public async Task<ActionResult<WorkspaceDto>> Accept(AcceptInviteRequest request, CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new AcceptInviteCommand(request.Token), cancellationToken));
}
