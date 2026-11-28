namespace TeamFlow.Notifications.Services;

public interface ISmtpEmailSender
{
    Task<string> SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default);
}
