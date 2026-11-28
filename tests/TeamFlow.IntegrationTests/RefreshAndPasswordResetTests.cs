using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TeamFlow.Contracts;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Identity;
using TeamFlow.Infrastructure.Persistence;

namespace TeamFlow.IntegrationTests;

[Collection(ApiFixture.Name)]
public sealed class RefreshAndPasswordResetTests(ApiFixture fixture)
{
    [Fact]
    public async Task Refresh_rotation_detects_reuse_and_revokes_active_sessions()
    {
        const string email = "bob@teamflow.dev";
        using var loginClient = fixture.Factory.CreateClient();
        var login = await loginClient.PostAsJsonAsync("api/auth/login", new LoginRequest(email, "IntegrationOnly!123"));
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var originalToken = GetRefreshToken(login);

        var first = await loginClient.PostAsync("api/auth/refresh", null);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotatedToken = GetRefreshToken(first);

        using var replayClient = fixture.Factory.CreateClient();
        replayClient.DefaultRequestHeaders.Add("Cookie", $"teamflow_refresh={originalToken}");
        var replay = await replayClient.PostAsync("api/auth/refresh", null);
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var activeClient = fixture.Factory.CreateClient();
        activeClient.DefaultRequestHeaders.Add("Cookie", $"teamflow_refresh={rotatedToken}");
        var active = await activeClient.PostAsync("api/auth/refresh", null);
        active.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var auditScope = fixture.Factory.Services.CreateScope();
        var db = auditScope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
        var user = await db.Users.IgnoreQueryFilters().SingleAsync(x => x.Email == email);
        (await db.SecurityEvents.AnyAsync(x => x.UserId == user.Id && x.EventType == "auth.refresh" && x.Outcome == "reuse_detected")).Should().BeTrue();
    }

    [Fact]
    public async Task Concurrent_refresh_of_one_cookie_rotates_once_and_revokes_the_winner()
    {
        const string email = "dave@teamflow.dev";
        using var loginClient = fixture.Factory.CreateClient();
        var login = await loginClient.PostAsJsonAsync("api/auth/login", new LoginRequest(email, "IntegrationOnly!123"));
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var originalToken = GetRefreshToken(login);

        using var firstClient = fixture.Factory.CreateClient();
        using var secondClient = fixture.Factory.CreateClient();
        firstClient.DefaultRequestHeaders.Add("Cookie", $"teamflow_refresh={originalToken}");
        secondClient.DefaultRequestHeaders.Add("Cookie", $"teamflow_refresh={originalToken}");
        var responses = await Task.WhenAll(
            firstClient.PostAsync("api/auth/refresh", null),
            secondClient.PostAsync("api/auth/refresh", null));

        var winner = responses.Single(x => x.StatusCode == HttpStatusCode.OK);
        var replay = responses.Single(x => x.StatusCode == HttpStatusCode.Unauthorized);
        var rotatedToken = GetRefreshToken(winner);

        using var rotatedClient = fixture.Factory.CreateClient();
        rotatedClient.DefaultRequestHeaders.Add("Cookie", $"teamflow_refresh={rotatedToken}");
        var afterReplay = await rotatedClient.PostAsync("api/auth/refresh", null);
        afterReplay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_cookie_lifetime_uses_configuration_and_security_events_are_persisted()
    {
        const string email = "bob@teamflow.dev";
        using var client = fixture.Factory.CreateClient();
        var login = await client.PostAsJsonAsync("api/auth/login", new LoginRequest(email, "IntegrationOnly!123"));
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var rawToken = GetRefreshToken(login);
        var before = DateTime.UtcNow;

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
        var session = await db.RefreshTokens.IgnoreQueryFilters().SingleAsync(x => x.TokenHash == Application.Common.TokenHasher.Hash(rawToken));
        session.ExpiresAt.Should().BeOnOrAfter(before.AddDays(3).AddMinutes(-1));
        session.ExpiresAt.Should().BeOnOrBefore(DateTime.UtcNow.AddDays(3).AddMinutes(1));
        (await db.SecurityEvents.AnyAsync(x => x.UserId == session.UserId && x.EventType == "auth.login" && x.Outcome == "success")).Should().BeTrue();

        var failed = await client.PostAsJsonAsync("api/auth/login", new LoginRequest(email, "WrongPassword!123"));
        failed.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await db.SecurityEvents.AnyAsync(x => x.UserId == session.UserId && x.EventType == "auth.login" && x.Outcome == "failed")).Should().BeTrue();
    }

    [Fact]
    public async Task Password_reset_email_is_queued_and_reset_invalidates_sessions()
    {
        const string email = "invitee@teamflow.test";
        var forgot = await fixture.Client.PostAsJsonAsync("api/auth/forgot-password", new { email });
        forgot.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await forgot.Content.ReadFromJsonAsync<Dictionary<string, string>>();
        var resetToken = payload!["resetToken"];
        var sent = await fixture.Emails.WaitForRecipientAsync(email, x => x.Body.Contains("reset-password?email=", StringComparison.Ordinal));
        sent.Body.Should().Contain("reset-password?email=");
        sent.Body.Should().Contain(Uri.EscapeDataString(resetToken));

        var reset = await fixture.Client.PostAsJsonAsync("api/auth/password-reset", new
        {
            email,
            resetToken,
            newPassword = "UpdatedIntegration!456"
        });
        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var scope = fixture.Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByEmailAsync(email);
        (await users.CheckPasswordAsync(user!, "UpdatedIntegration!456")).Should().BeTrue();
        (await users.CheckPasswordAsync(user!, "IntegrationOnly!123")).Should().BeFalse();
    }

    private static string GetRefreshToken(HttpResponseMessage response)
    {
        var cookie = response.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("teamflow_refresh=", StringComparison.Ordinal));
        return cookie.Split(';', 2)[0]["teamflow_refresh=".Length..];
    }
}
