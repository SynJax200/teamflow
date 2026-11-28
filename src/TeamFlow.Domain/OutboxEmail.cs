using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public sealed class OutboxEmail
{
    private static readonly TimeSpan ProcessingLease = TimeSpan.FromMinutes(10);

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string ToEmail { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public OutboxEmailStatus Status { get; private set; } = OutboxEmailStatus.Pending;
    public int AttemptCount { get; private set; }
    public string? LastError { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime NextAttemptAt { get; private set; } = DateTime.UtcNow;
    public DateTime? ProcessingStartedAt { get; private set; }
    public DateTime? SentAt { get; private set; }
    public Guid RowVersion { get; private set; } = Guid.NewGuid();

    private OutboxEmail()
    {
    }

    public OutboxEmail(string toEmail, string subject, string body)
    {
        if (string.IsNullOrWhiteSpace(toEmail) || toEmail.Trim().Length > 256)
            throw new DomainException("A valid recipient email is required.");
        if (string.IsNullOrWhiteSpace(subject) || subject.Trim().Length > 300 || subject.Any(char.IsControl))
            throw new DomainException("A valid email subject is required.");
        if (string.IsNullOrWhiteSpace(body) || body.Length > 100_000)
            throw new DomainException("A valid email body is required.");

        ToEmail = toEmail.Trim();
        Subject = subject.Trim();
        Body = body;
    }

    public bool TryStart(DateTime now)
    {
        if (Status == OutboxEmailStatus.Sent || Status == OutboxEmailStatus.Failed)
            return false;
        if (Status == OutboxEmailStatus.Pending && NextAttemptAt > now)
            return false;
        if (Status == OutboxEmailStatus.Processing && ProcessingStartedAt > now - ProcessingLease)
            return false;

        Status = OutboxEmailStatus.Processing;
        ProcessingStartedAt = now;
        NextAttemptAt = now;
        RowVersion = Guid.NewGuid();
        return true;
    }

    public void Complete(DateTime now)
    {
        if (Status != OutboxEmailStatus.Processing)
            throw new DomainException("Only a processing email can be completed.");

        Status = OutboxEmailStatus.Sent;
        SentAt = now;
        LastError = null;
        ProcessingStartedAt = null;
        RowVersion = Guid.NewGuid();
    }

    public void Fail(string error, DateTime now, int maxAttempts)
    {
        if (Status != OutboxEmailStatus.Processing)
            throw new DomainException("Only a processing email can fail.");
        if (maxAttempts < 1)
            throw new DomainException("At least one delivery attempt is required.");

        AttemptCount++;
        LastError = string.IsNullOrWhiteSpace(error) ? "Unknown email delivery failure." : error[..Math.Min(error.Length, 1000)];
        ProcessingStartedAt = null;
        if (AttemptCount >= maxAttempts)
        {
            Status = OutboxEmailStatus.Failed;
        }
        else
        {
            Status = OutboxEmailStatus.Pending;
            NextAttemptAt = now.AddSeconds(Math.Pow(2, AttemptCount - 1) * 15);
        }
        RowVersion = Guid.NewGuid();
    }
}
