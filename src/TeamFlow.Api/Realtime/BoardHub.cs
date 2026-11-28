using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;
using TeamFlow.Infrastructure.Persistence;

namespace TeamFlow.Api.Realtime;

[Authorize]
public sealed class BoardHub : Hub
{
    private readonly IMembershipService _memberships;
    private readonly TeamFlowDbContext _db;

    public BoardHub(IMembershipService memberships, TeamFlowDbContext db)
    {
        _memberships = memberships;
        _db = db;
    }

    public async Task JoinProject(string projectId, string? requestedWorkspaceId = null)
    {
        var context = Context.GetHttpContext();
        var workspaceValue = requestedWorkspaceId ?? context?.Request.Query["workspaceId"].ToString();
        if (!Guid.TryParse(projectId, out var id) || !Guid.TryParse(workspaceValue, out var workspaceId))
            throw new HubException("A valid project and workspace are required.");
        if (!Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            throw new HubException("Authentication is required.");
        var role = await _memberships.ValidateAsync(userId, workspaceId, Context.ConnectionAborted);
        if (role is null)
            throw new HubException("Workspace membership is required.");
        var exists = await _db.Projects.AsNoTracking().AnyAsync(x => x.Id == id && x.WorkspaceId == workspaceId, Context.ConnectionAborted);
        if (!exists)
            throw new HubException("Project is not available in this workspace.");
        await Groups.AddToGroupAsync(Context.ConnectionId, ProjectGroup(id), Context.ConnectionAborted);
    }

    public override async Task OnConnectedAsync()
    {
        if (Guid.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        await base.OnConnectedAsync();
    }

    public Task LeaveProject(string projectId) =>
        Guid.TryParse(projectId, out var id)
            ? Groups.RemoveFromGroupAsync(Context.ConnectionId, ProjectGroup(id), Context.ConnectionAborted)
            : Task.CompletedTask;

    public static string ProjectGroup(Guid projectId) => $"project-{projectId:N}";
    public static string UserGroup(Guid userId) => $"user-{userId:N}";
}
