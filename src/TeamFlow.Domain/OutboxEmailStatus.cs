namespace TeamFlow.Domain;

public enum OutboxEmailStatus
{
    Pending,
    Processing,
    Sent,
    Failed
}
