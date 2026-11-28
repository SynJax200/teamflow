namespace TeamFlow.Application.Abstractions;

public sealed record EmailMessage(string ToEmail, string Subject, string Body);

public interface IEmailQueue
{
    void Enqueue(EmailMessage message);
}
