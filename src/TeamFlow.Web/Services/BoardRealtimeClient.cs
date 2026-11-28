using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR.Client;
using TeamFlow.Contracts;

namespace TeamFlow.Web.Services;

public sealed class BoardRealtimeClient
{
    private readonly SemaphoreSlim _startLock = new(1, 1);

    public event Func<TaskDto, Task>? TaskChanged;
    public event Func<NotificationDto, Task>? NotificationReceived;
    public event Action? ConnectionStateChanged;
    public HubConnection? Connection { get; private set; }

    public async Task StartAsync(string hubUrl, Func<Task<string?>> accessTokenProvider)
    {
        await _startLock.WaitAsync();
        try
        {
            if (Connection?.State is HubConnectionState.Connected or HubConnectionState.Connecting)
                return;
            if (Connection is null)
            {
                Connection = new HubConnectionBuilder()
                    .WithUrl(hubUrl, options => options.AccessTokenProvider = accessTokenProvider)
                    .WithAutomaticReconnect()
                    .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
                    .Build();
                Connection.On<TaskDto>("TaskChanged", task => TaskChanged?.Invoke(task) ?? Task.CompletedTask);
                Connection.On<NotificationDto>("Notification", notification => NotificationReceived?.Invoke(notification) ?? Task.CompletedTask);
                Connection.Reconnecting += _ =>
                {
                    ConnectionStateChanged?.Invoke();
                    return Task.CompletedTask;
                };
                Connection.Closed += _ =>
                {
                    ConnectionStateChanged?.Invoke();
                    return Task.CompletedTask;
                };
                Connection.Reconnected += async _ =>
                {
                    if (CurrentProjectId is { } projectId && CurrentWorkspaceId is { } workspaceId)
                        await Connection.InvokeAsync("JoinProject", projectId, workspaceId.ToString());
                    ConnectionStateChanged?.Invoke();
                };
            }
            await Connection.StartAsync();
            if (CurrentProjectId is { } projectId && CurrentWorkspaceId is { } workspaceId)
                await Connection.InvokeAsync("JoinProject", projectId, workspaceId.ToString());
            ConnectionStateChanged?.Invoke();
        }
        finally
        {
            _startLock.Release();
        }
    }

    public Guid? CurrentProjectId { get; private set; }
    public Guid? CurrentWorkspaceId { get; private set; }

    public async Task JoinProjectAsync(Guid projectId, Guid workspaceId)
    {
        CurrentProjectId = projectId;
        CurrentWorkspaceId = workspaceId;
        if (Connection?.State == HubConnectionState.Connected)
            await Connection.InvokeAsync("JoinProject", projectId, workspaceId.ToString());
    }

    public async Task LeaveProjectAsync()
    {
        if (Connection?.State == HubConnectionState.Connected && CurrentProjectId is { } projectId)
            await Connection.InvokeAsync("LeaveProject", projectId);
        CurrentProjectId = null;
        CurrentWorkspaceId = null;
    }

    public async ValueTask DisposeAsync()
    {
        var connection = Connection;
        Connection = null;
        CurrentProjectId = null;
        CurrentWorkspaceId = null;
        if (connection is not null)
            await connection.DisposeAsync();
    }
}
