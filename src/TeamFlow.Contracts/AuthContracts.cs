namespace TeamFlow.Contracts;

public sealed record RegisterRequest(string Email, string DisplayName, string Password);
public sealed record LoginRequest(string Email, string Password);

public sealed record AuthResponse(string AccessToken, DateTime AccessTokenExpiresAt, UserDto User);
public sealed record RefreshResponse(string AccessToken, DateTime AccessTokenExpiresAt);
public sealed record UserDto(Guid Id, string Email, string DisplayName);
