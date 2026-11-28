using Grpc.Core;
using Microsoft.Extensions.Options;
using TeamFlow.Contracts.Email;

namespace TeamFlow.Infrastructure.Notifications;

public sealed class GrpcEmailSender(
    EmailService.EmailServiceClient client,
    IOptions<NotificationGrpcOptions> options) : IEmailSender
{
    public async Task<string> SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var headers = new Metadata();
        headers.Add("x-teamflow-api-key", settings.ApiKey);

        using var call = client.SendAsync(
            new SendEmailRequest { ToEmail = toEmail, Subject = subject, Body = body },
            new CallOptions(headers, deadline: DateTime.UtcNow.AddSeconds(settings.TimeoutSeconds)));
        var reply = await call.ResponseAsync.WaitAsync(cancellationToken);
        return reply.MessageId;
    }
}
