using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Domain;

public sealed class SecurityEvent
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public DateTime OccurredAt { get; private set; } = DateTime.UtcNow;
    public Guid? UserId { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string Outcome { get; private set; } = string.Empty;
    public string? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }

    private SecurityEvent()
    {
    }

    public SecurityEvent(string eventType, string outcome, Guid? userId, string? ipAddress, string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(eventType))
            throw new DomainException("Security event type is required.");
        if (string.IsNullOrWhiteSpace(outcome))
            throw new DomainException("Security event outcome is required.");

        EventType = eventType;
        Outcome = outcome;
        UserId = userId;
        IpAddress = string.IsNullOrWhiteSpace(ipAddress) ? null : ipAddress[..Math.Min(ipAddress.Length, 64)];
        UserAgent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent[..Math.Min(userAgent.Length, 256)];
    }
}
