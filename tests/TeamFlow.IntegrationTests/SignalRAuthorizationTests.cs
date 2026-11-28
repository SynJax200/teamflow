using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace TeamFlow.IntegrationTests;

[Collection(ApiFixture.Name)]
public sealed class SignalRAuthorizationTests(ApiFixture fixture)
{
    [Fact]
    public async Task Outsider_cannot_join_a_guessed_project_group()
    {
        using var handler = fixture.Factory.Server.CreateHandler();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(fixture.Client.BaseAddress!, "hubs/board"), options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(fixture.TokenFor("charlie@teamflow.dev"));
                options.HttpMessageHandlerFactory = _ => handler;
            })
            .Build();

        try
        {
            await connection.StartAsync();
            var action = () => connection.InvokeAsync("JoinProject", fixture.AcmeProjectId.ToString(), fixture.AcmeWorkspaceId.ToString());

            await action.Should().ThrowAsync<HubException>().WithMessage("*Workspace membership is required.*");
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }

    [Fact]
    public async Task Member_can_join_a_project_in_the_active_workspace()
    {
        using var handler = fixture.Factory.Server.CreateHandler();
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(fixture.Client.BaseAddress!, "hubs/board"), options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(fixture.TokenFor("bob@teamflow.dev"));
                options.HttpMessageHandlerFactory = _ => handler;
            })
            .Build();

        try
        {
            await connection.StartAsync();
            var action = () => connection.InvokeAsync("JoinProject", fixture.AcmeProjectId.ToString(), fixture.AcmeWorkspaceId.ToString());
            await action.Should().NotThrowAsync();
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }
}
