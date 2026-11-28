using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Abstractions;

namespace TeamFlow.Infrastructure.Identity;

public sealed class UserDirectory : IUserDirectory
{
    private readonly UserManager<AppUser> _users;

    public UserDirectory(UserManager<AppUser> users)
    {
        _users = users;
    }

    public async Task<UserSummary?> FindByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        return user is null ? null : ToSummary(user);
    }

    public async Task<UserSummary?> FindByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var user = await _users.FindByEmailAsync(email);
        return user is null ? null : ToSummary(user);
    }

    public async Task<IReadOnlyList<UserSummary>> GetByIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
            return [];
        var users = await _users.Users
            .AsNoTracking()
            .Where(x => userIds.Contains(x.Id))
            .ToListAsync(cancellationToken);
        return users.Select(ToSummary).ToList();
    }

    private static UserSummary ToSummary(AppUser user) => new(user.Id, user.Email ?? string.Empty, user.DisplayName);
}
