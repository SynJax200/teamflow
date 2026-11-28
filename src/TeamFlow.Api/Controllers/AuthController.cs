using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TeamFlow.Api.Authentication;
using TeamFlow.Application.Abstractions;
using TeamFlow.Application.Common;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Identity;
using TeamFlow.Infrastructure.Persistence;

namespace TeamFlow.Api.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("auth")]
public sealed class AuthController : ControllerBase
{
    private readonly UserManager<AppUser> _users;
    private readonly SignInManager<AppUser> _signIn;
    private readonly TeamFlowDbContext _db;
    private readonly JwtTokenService _tokens;
    private readonly JwtOptions _jwtOptions;
    private readonly AuthCookieService _cookies;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<AuthController> _logger;
    private readonly IEmailQueue _emailQueue;
    private readonly IConfiguration _configuration;

    public AuthController(
        UserManager<AppUser> users,
        SignInManager<AppUser> signIn,
        TeamFlowDbContext db,
        JwtTokenService tokens,
        IOptions<JwtOptions> jwtOptions,
        AuthCookieService cookies,
        ICurrentUser currentUser,
        ILogger<AuthController> logger,
        IEmailQueue emailQueue,
        IConfiguration configuration)
    {
        _users = users;
        _signIn = signIn;
        _db = db;
        _tokens = tokens;
        _jwtOptions = jwtOptions.Value;
        _cookies = cookies;
        _currentUser = currentUser;
        _logger = logger;
        _emailQueue = emailQueue;
        _configuration = configuration;
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        await ValidateAsync(request, new RegisterRequestValidator(), cancellationToken);
        var email = request.Email.Trim().ToLowerInvariant();
        if (await _users.FindByEmailAsync(email) is not null)
            throw new InvalidOperationException("An account with this email already exists.");

        var user = new AppUser
        {
            Email = email,
            UserName = email,
            DisplayName = request.DisplayName.Trim(),
            EmailConfirmed = true
        };
        var result = await _users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(x => x.Description)));
        return await IssueSessionAsync(user, "auth.registered", cancellationToken);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        await ValidateAsync(request, new LoginRequestValidator(), cancellationToken);
        var user = await _users.FindByEmailAsync(request.Email.Trim().ToLowerInvariant());
        if (user is null)
        {
            await RecordSecurityEventAsync("auth.login", "unknown_user", null, cancellationToken);
            throw new UnauthorizedAccessException("Invalid email or password.");
        }
        var result = await _signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            await RecordSecurityEventAsync("auth.login", result.IsLockedOut ? "locked_out" : "failed", user.Id, cancellationToken);
            throw new UnauthorizedAccessException(result.IsLockedOut ? "Account is temporarily locked." : "Invalid email or password.");
        }
        return await IssueSessionAsync(user, "auth.login", cancellationToken);
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me(CancellationToken cancellationToken)
    {
        var userId = WorkspaceAuthorization.RequireUser(_currentUser);
        var user = await _users.FindByIdAsync(userId.ToString())
            ?? throw new UnauthorizedAccessException("Account is unavailable.");
        return Ok(new UserDto(user.Id, user.Email ?? string.Empty, user.DisplayName));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<RefreshResponse>> Refresh(CancellationToken cancellationToken)
    {
        var rawToken = _cookies.GetRefreshCookie();
        if (string.IsNullOrWhiteSpace(rawToken))
            throw new UnauthorizedAccessException("Refresh session is missing.");
        var hash = TokenHasher.Hash(rawToken);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var stored = await _db.RefreshTokens
            .FromSqlInterpolated<RefreshToken>($"SELECT * FROM \"RefreshTokens\" WHERE \"TokenHash\" = {hash} FOR UPDATE")
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(cancellationToken);
        var now = DateTime.UtcNow;
        if (stored is null)
        {
            CreateSecurityEvent("auth.refresh", "invalid", null);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new UnauthorizedAccessException("Refresh session is invalid.");
        }
        if (stored.RevokedAt is not null)
        {
            var activeTokens = await _db.RefreshTokens.Where(x => x.UserId == stored.UserId && x.RevokedAt == null).ToListAsync(cancellationToken);
            foreach (var token in activeTokens)
                token.Revoke(now, _currentUser.IpAddress);
            CreateSecurityEvent("auth.refresh", "reuse_detected", stored.UserId);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            _logger.LogWarning("Refresh token reuse detected for user {UserId}; all active sessions revoked", stored.UserId);
            throw new UnauthorizedAccessException("Refresh token reuse detected. Please sign in again.");
        }
        if (stored.ExpiresAt <= now)
        {
            CreateSecurityEvent("auth.refresh", "expired", stored.UserId);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new UnauthorizedAccessException("Refresh session has expired.");
        }

        var user = await _users.FindByIdAsync(stored.UserId.ToString());
        if (user is null)
        {
            CreateSecurityEvent("auth.refresh", "account_unavailable", stored.UserId);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new UnauthorizedAccessException("Account is unavailable.");
        }
        var access = _tokens.CreateAccessToken(user);
        var newRawToken = TokenHasher.NewToken();
        var newHash = TokenHasher.Hash(newRawToken);
        var refreshExpiresAt = now.AddDays(_jwtOptions.RefreshTokenDays);
        stored.Revoke(now, _currentUser.IpAddress, newHash);
        _db.RefreshTokens.Add(new RefreshToken(user.Id, newHash, refreshExpiresAt, _currentUser.IpAddress));
        CreateSecurityEvent("auth.refresh", "rotated", user.Id);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _cookies.SetRefreshCookie(newRawToken, refreshExpiresAt);
        return new RefreshResponse(access.Token, access.ExpiresAt);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var rawToken = _cookies.GetRefreshCookie();
        if (!string.IsNullOrWhiteSpace(rawToken))
        {
            var stored = await _db.RefreshTokens.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.TokenHash == TokenHasher.Hash(rawToken), cancellationToken);
            if (stored?.RevokedAt is null)
            {
                stored!.Revoke(DateTime.UtcNow, _currentUser.IpAddress);
                CreateSecurityEvent("auth.logout", "success", stored.UserId);
                await _db.SaveChangesAsync(cancellationToken);
            }
        }
        _cookies.ClearRefreshCookie();
        return NoContent();
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        await ValidateAsync(request, new ForgotPasswordRequestValidator(), cancellationToken);
        var user = await _users.FindByEmailAsync(request.Email.Trim().ToLowerInvariant());
        if (user is null)
            return Accepted();
        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var configuredUrl = _configuration["RENDER_EXTERNAL_URL"];
        if (string.IsNullOrWhiteSpace(configuredUrl))
            configuredUrl = _configuration["Web:BaseUrl"] ?? "http://localhost:8080";
        if (!Uri.TryCreate(configuredUrl, UriKind.Absolute, out var webBaseUrl) ||
            (webBaseUrl.Scheme != Uri.UriSchemeHttp && webBaseUrl.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Web:BaseUrl must be an absolute HTTP(S) URL.");
        var resetUrl = new Uri(webBaseUrl, $"reset-password?email={Uri.EscapeDataString(user.Email ?? string.Empty)}&token={Uri.EscapeDataString(token)}");
        _emailQueue.Enqueue(new EmailMessage(
            user.Email ?? string.Empty,
            "Reset your TeamFlow password",
            $"A password reset was requested for your TeamFlow account.\n\nReset your password: {resetUrl}\n\nIf you did not request this, you can ignore this email."));
        CreateSecurityEvent("auth.password_reset", "requested", user.Id);
        await _db.SaveChangesAsync(cancellationToken);
        if (HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment())
            return Ok(new { resetToken = token });
        _logger.LogInformation("Password reset email queued for user {UserId}", user.Id);
        return Accepted();
    }

    [HttpPost("password-reset")]
    [AllowAnonymous]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        await ValidateAsync(request, new ResetPasswordRequestValidator(), cancellationToken);
        var user = await _users.FindByEmailAsync(request.Email.Trim().ToLowerInvariant());
        if (user is null)
            return NoContent();
        var result = await _users.ResetPasswordAsync(user, request.ResetToken, request.NewPassword);
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(x => x.Description)));
        var sessions = await _db.RefreshTokens.Where(x => x.UserId == user.Id && x.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var session in sessions)
            session.Revoke(DateTime.UtcNow, _currentUser.IpAddress);
        CreateSecurityEvent("auth.password_reset", "completed", user.Id);
        await _db.SaveChangesAsync(cancellationToken);
        _cookies.ClearRefreshCookie();
        return NoContent();
    }

    private async Task<AuthResponse> IssueSessionAsync(AppUser user, string eventType, CancellationToken cancellationToken)
    {
        var access = _tokens.CreateAccessToken(user);
        var rawRefresh = TokenHasher.NewToken();
        var refreshExpiresAt = DateTime.UtcNow.AddDays(_jwtOptions.RefreshTokenDays);
        _db.RefreshTokens.Add(new RefreshToken(user.Id, TokenHasher.Hash(rawRefresh), refreshExpiresAt, _currentUser.IpAddress));
        CreateSecurityEvent(eventType, "success", user.Id);
        await _db.SaveChangesAsync(cancellationToken);
        _cookies.SetRefreshCookie(rawRefresh, refreshExpiresAt);
        return new AuthResponse(access.Token, access.ExpiresAt, new UserDto(user.Id, user.Email ?? string.Empty, user.DisplayName));
    }

    private void CreateSecurityEvent(string eventType, string outcome, Guid? userId)
    {
        _db.SecurityEvents.Add(new SecurityEvent(
            eventType,
            outcome,
            userId,
            _currentUser.IpAddress,
            HttpContext.Request.Headers.UserAgent.ToString()));
        _logger.LogInformation("Security event {EventType} {Outcome} for user {UserId}", eventType, outcome, userId);
    }

    private async Task RecordSecurityEventAsync(string eventType, string outcome, Guid? userId, CancellationToken cancellationToken)
    {
        CreateSecurityEvent(eventType, outcome, userId);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static async Task ValidateAsync<TRequest>(TRequest request, IValidator<TRequest> validator, CancellationToken cancellationToken)
    {
        var result = await validator.ValidateAsync(request, cancellationToken);
        if (!result.IsValid)
            throw new ValidationException(result.Errors);
    }

    private sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
    {
        public RegisterRequestValidator()
        {
            RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
            RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(120);
            RuleFor(x => x.Password).NotEmpty().MinimumLength(12).MaximumLength(128);
        }
    }

    private sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
    {
        public LoginRequestValidator()
        {
            RuleFor(x => x.Email).NotEmpty().EmailAddress();
            RuleFor(x => x.Password).NotEmpty();
        }
    }

    private sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
    {
        public ForgotPasswordRequestValidator() => RuleFor(x => x.Email).NotEmpty().EmailAddress();
    }

    private sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
    {
        public ResetPasswordRequestValidator()
        {
            RuleFor(x => x.Email).NotEmpty().EmailAddress();
            RuleFor(x => x.ResetToken).NotEmpty();
            RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(12).MaximumLength(128);
        }
    }
}

public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Email, string ResetToken, string NewPassword);
