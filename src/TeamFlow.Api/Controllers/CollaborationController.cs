using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TeamFlow.Api.Security;
using TeamFlow.Application.Features.Collaboration;
using TeamFlow.Contracts;

namespace TeamFlow.Api.Controllers;

[ApiController]
[Authorize]
[RequireWorkspace]
[Route("api/collaboration")]
public sealed class CollaborationController : ControllerBase
{
    private readonly ISender _sender;

    public CollaborationController(ISender sender)
    {
        _sender = sender;
    }

    [HttpGet("activity")]
    public async Task<ActionResult<IReadOnlyList<ActivityDto>>> Activity([FromQuery] int take = 50, CancellationToken cancellationToken = default) =>
        Ok(await _sender.Send(new ListActivityQuery(take), cancellationToken));

    [HttpGet("notifications")]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> Notifications(CancellationToken cancellationToken) =>
        Ok(await _sender.Send(new ListNotificationsQuery(), cancellationToken));

    [HttpPost("notifications/{notificationId:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid notificationId, CancellationToken cancellationToken)
    {
        await _sender.Send(new MarkNotificationReadCommand(notificationId), cancellationToken);
        return NoContent();
    }
}
