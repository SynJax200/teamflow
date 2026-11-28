using Grpc.Core;
using TeamFlow.Contracts.Email;

namespace TeamFlow.Notifications.Services;

public sealed class EmailDeliveryService(ISmtpEmailSender sender, ILogger<EmailDeliveryService> logger) : EmailService.EmailServiceBase
{
    public override async Task<SendEmailReply> Send(SendEmailRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.ToEmail) || request.ToEmail.Length > 256 ||
            string.IsNullOrWhiteSpace(request.Subject) || request.Subject.Length > 300 || request.Subject.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(request.Body) || request.Body.Length > 100_000)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "The email request is invalid."));
        }

        try
        {
            var messageId = await sender.SendAsync(request.ToEmail, request.Subject, request.Body, context.CancellationToken);
            return new SendEmailReply { MessageId = messageId };
        }
        catch (RpcException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "SMTP delivery failed for outbox message");
            throw new RpcException(new Status(StatusCode.Internal, "Email delivery failed."));
        }
    }
}
