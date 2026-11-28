namespace TeamFlow.Application.Abstractions;

public sealed record UserSummary(Guid Id, string Email, string DisplayName);

public interface IUserDirectory
{
    Task<UserSummary?> FindByIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<UserSummary?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserSummary>> GetByIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
}
