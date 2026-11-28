namespace TeamFlow.Infrastructure.Notifications;

public sealed class NotificationGrpcOptions
{
    public const string SectionName = "GrpcNotifications";
    public string Address { get; set; } = "http://localhost:5270";
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 15;
}
