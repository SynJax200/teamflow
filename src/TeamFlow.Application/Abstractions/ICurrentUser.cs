namespace TeamFlow.Application.Abstractions;

public interface ICurrentUser
{
    Guid? UserId { get; }
    string? Email { get; }
    string? DisplayName { get; }
    string? IpAddress { get; }
    bool IsAuthenticated { get; }
}
