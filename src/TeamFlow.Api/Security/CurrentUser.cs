using System.Security.Claims;
using TeamFlow.Api.Authentication;
using TeamFlow.Application.Abstractions;

namespace TeamFlow.Api.Security;

public sealed class CurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _http;

    public CurrentUser(IHttpContextAccessor http)
    {
        _http = http;
    }

    public Guid? UserId => Guid.TryParse(_http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    public string? Email => _http.HttpContext?.User.FindFirstValue(ClaimTypes.Email);
    public string? DisplayName => _http.HttpContext?.User.FindFirstValue(JwtTokenService.DisplayNameClaim);
    public string? IpAddress => _http.HttpContext?.Connection.RemoteIpAddress?.ToString();
    public bool IsAuthenticated => _http.HttpContext?.User.Identity?.IsAuthenticated == true;
}
