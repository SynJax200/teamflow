using Microsoft.AspNetCore.Http;

namespace TeamFlow.Api.Authentication;

public sealed class AuthCookieService
{
    public const string RefreshCookieName = "teamflow_refresh";

    private readonly IHttpContextAccessor _http;
    private readonly IWebHostEnvironment _environment;

    public AuthCookieService(IHttpContextAccessor http, IWebHostEnvironment environment)
    {
        _http = http;
        _environment = environment;
    }

    public void SetRefreshCookie(string token, DateTime expiresAt)
    {
        var response = _http.HttpContext?.Response ?? throw new InvalidOperationException("HTTP response is unavailable.");
        response.Cookies.Append(RefreshCookieName, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = _environment.IsProduction(),
            SameSite = SameSiteMode.Strict,
            Path = "/api/auth",
            Expires = expiresAt
        });
    }

    public string? GetRefreshCookie() => _http.HttpContext?.Request.Cookies[RefreshCookieName];

    public void ClearRefreshCookie()
    {
        var response = _http.HttpContext?.Response ?? throw new InvalidOperationException("HTTP response is unavailable.");
        response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = _environment.IsProduction(),
            SameSite = SameSiteMode.Strict,
            Path = "/api/auth"
        });
    }
}
