namespace TeamFlow.Infrastructure.Notifications;

public interface IEmailSender
{
    Task<string> SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default);
}
