using TeamFlow.Application.Abstractions;
using TeamFlow.Domain;

namespace TeamFlow.Infrastructure.Notifications;

public sealed class EmailQueue(IAppDbContext db) : IEmailQueue
{
    public void Enqueue(EmailMessage message) =>
        db.OutboxEmails.Add(new OutboxEmail(message.ToEmail, message.Subject, message.Body));
}
