using Microsoft.AspNetCore.SignalR;
using TeamFlow.Application.Abstractions;
using TeamFlow.Api.Realtime;

namespace TeamFlow.Api.Notifications;

public sealed class SignalRNotificationService : INotificationService
{
    private readonly IHubContext<BoardHub> _hub;
    private readonly ILogger<SignalRNotificationService> _logger;

    public SignalRNotificationService(IHubContext<BoardHub> hub, ILogger<SignalRNotificationService> logger)
    {
        _hub = hub;
        _logger = logger;
    }

    public async Task SendToProjectAsync(Guid projectId, string method, object payload, CancellationToken cancellationToken = default)
    {
        try
        {
            await _hub.Clients.Group(BoardHub.ProjectGroup(projectId)).SendCoreAsync(method, [payload], cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Real-time project notification failed for {ProjectId}", projectId);
        }
    }

    public async Task SendToUserAsync(Guid userId, string method, object payload, CancellationToken cancellationToken = default)
    {
        try
        {
            await _hub.Clients.Group(BoardHub.UserGroup(userId)).SendCoreAsync(method, [payload], cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Real-time user notification failed for {UserId}", userId);
        }
    }
}
