namespace TeamFlow.Application.Abstractions;

public interface INotificationService
{
    Task SendToProjectAsync(Guid projectId, string method, object payload, CancellationToken cancellationToken = default);
    Task SendToUserAsync(Guid userId, string method, object payload, CancellationToken cancellationToken = default);
}
