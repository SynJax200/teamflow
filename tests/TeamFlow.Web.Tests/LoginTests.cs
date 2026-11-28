using System.Net;
using System.Text;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor.Services;
using TeamFlow.Contracts;
using TeamFlow.Web.Pages;
using TeamFlow.Web.Services;

namespace TeamFlow.Web.Tests;

public sealed class LoginTests
{
    [Theory]
    [InlineData("/projects/123", "/projects/123")]
    [InlineData("//external.example", "/")]
    [InlineData("https://external.example", "/")]
    public async Task Login_uses_only_safe_local_return_urls(string returnUrl, string expectedPath)
    {
        await using var context = new BunitContext();
        context.Services.AddMudServices();
        context.Services.AddSingleton<IJSRuntime, TestJSRuntime>();
        var handler = new StubHttpHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") };
        var session = new SessionState(http);
        context.Services.AddSingleton(session);
        context.Services.AddSingleton(new ApiClient(http, session, new TestJSRuntime()));
        context.Services.AddSingleton(new WebRuntimeOptions(false));

        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(navigation.GetUriWithQueryParameter("returnUrl", returnUrl));
        var cut = context.Render<Login>();
        cut.FindAll("input")[0].Input("alice@teamflow.dev");
        cut.FindAll("input")[1].Input("LocalDevOnly!123");
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Sign in").Click();

        cut.WaitForState(() => new Uri(navigation.Uri).AbsolutePath == expectedPath);
        Assert.Equal(expectedPath, new Uri(navigation.Uri).AbsolutePath);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Login_demo_accounts_are_only_available_in_development(bool isDevelopment)
    {
        await using var context = new BunitContext();
        context.Services.AddMudServices();
        context.Services.AddSingleton<IJSRuntime, TestJSRuntime>();
        var handler = new StubHttpHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") };
        var session = new SessionState(http);
        context.Services.AddSingleton(session);
        context.Services.AddSingleton(new ApiClient(http, session, new TestJSRuntime()));
        context.Services.AddSingleton(new WebRuntimeOptions(isDevelopment));

        var cut = context.Render<Login>();

        Assert.Equal(isDevelopment, cut.Markup.Contains("Development demo accounts"));
        Assert.Equal(string.Empty, cut.FindAll("input")[0].GetAttribute("value"));
        Assert.Equal(string.Empty, cut.FindAll("input")[1].GetAttribute("value"));
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Forgot password?").Click();
        Assert.Contains("Send reset link", cut.Markup);
    }

    private sealed class TestJSRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
    }

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = request.RequestUri!.AbsolutePath.EndsWith("/auth/login", StringComparison.Ordinal)
                ? """{"accessToken":"access-token","accessTokenExpiresAt":"2030-01-01T00:00:00Z","user":{"id":"e045bf49-6278-4da2-9656-8f88e1d28f40","email":"alice@teamflow.dev","displayName":"Alice"}}"""
                : "[]";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
