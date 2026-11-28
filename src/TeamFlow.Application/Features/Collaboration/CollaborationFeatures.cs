using MediatR;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Contracts;
using TeamFlow.Domain;

namespace TeamFlow.Application.Features.Collaboration;

public sealed record ListActivityQuery(int Take = 50) : IRequest<IReadOnlyList<ActivityDto>>;

public sealed class ListActivityQueryHandler : IRequestHandler<ListActivityQuery, IReadOnlyList<ActivityDto>>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IUserDirectory _users;

    public ListActivityQueryHandler(IAppDbContext db, ITenantContext tenant, IUserDirectory users)
    {
        _db = db;
        _tenant = tenant;
        _users = users;
    }

    public async Task<IReadOnlyList<ActivityDto>> Handle(ListActivityQuery request, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(_tenant);
        var activity = await _db.ActivityLogs.AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId)
            .OrderByDescending(x => x.Timestamp)
            .Take(Math.Clamp(request.Take, 1, 200))
            .ToListAsync(cancellationToken);
        var users = (await _users.GetByIdsAsync(activity.Select(x => x.ActorId).Distinct().ToList(), cancellationToken)).ToDictionary(x => x.Id);
        return activity.Select(x => new ActivityDto(x.Id, x.Action, x.EntityType, x.EntityId, users.GetValueOrDefault(x.ActorId)?.DisplayName ?? "Unknown", x.Timestamp, x.MetadataJson)).ToList();
    }
}

public sealed record ListNotificationsQuery : IRequest<IReadOnlyList<NotificationDto>>;

public sealed class ListNotificationsQueryHandler : IRequestHandler<ListNotificationsQuery, IReadOnlyList<NotificationDto>>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;

    public ListNotificationsQueryHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<NotificationDto>> Handle(ListNotificationsQuery request, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(_tenant);
        var userId = WorkspaceAuthorization.RequireUser(_currentUser);
        return await _db.Notifications.AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(50)
            .Select(x => new NotificationDto(x.Id, x.Type, x.Message, x.Link, x.CreatedAt, x.ReadAt))
            .ToListAsync(cancellationToken);
    }
}

public sealed record MarkNotificationReadCommand(Guid NotificationId) : IRequest;

public sealed class MarkNotificationReadCommandHandler : IRequestHandler<MarkNotificationReadCommand>
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;

    public MarkNotificationReadCommandHandler(IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
    }

    public async Task Handle(MarkNotificationReadCommand request, CancellationToken cancellationToken)
    {
        var (workspaceId, _, _) = WorkspaceAuthorization.Require(_tenant);
        var userId = WorkspaceAuthorization.RequireUser(_currentUser);
        var notification = await _db.Notifications.SingleOrDefaultAsync(x => x.Id == request.NotificationId && x.WorkspaceId == workspaceId && x.UserId == userId, cancellationToken)
            ?? throw new KeyNotFoundException("Notification was not found.");
        notification.MarkRead();
        await _db.SaveChangesAsync(cancellationToken);
    }
}
