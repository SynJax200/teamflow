using System.Net;
using FluentAssertions;
using TeamFlow.Contracts;
using TeamFlow.Domain;

namespace TeamFlow.IntegrationTests;

[Collection(ApiFixture.Name)]
public sealed class InvitationOutboxTests(ApiFixture fixture)
{
    [Fact]
    public async Task Invitation_is_persisted_and_delivered_through_outbox()
    {
        const string email = "invitee@teamflow.test";
        var response = await fixture.SendAsync(
            HttpMethod.Post,
            $"api/workspaces/{fixture.AcmeWorkspaceId}/invitations",
            "alice@teamflow.dev",
            fixture.AcmeWorkspaceId,
            new InviteMemberRequest(email, WorkspaceRole.Member));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var invitation = await fixture.ReadAsync<InvitationCreatedDto>(response);

        var sent = await fixture.Emails.WaitForRecipientAsync(email, x => x.Body.Contains("accept-invite?token=", StringComparison.Ordinal));
        sent.Subject.Should().Contain("Acme Delivery");
        sent.Body.Should().Contain("accept-invite?token=");
        sent.Body.Should().Contain(invitation!.Token);

        var accept = await fixture.SendAsync(
            HttpMethod.Post,
            "api/invitations/accept",
            email,
            body: new AcceptInviteRequest(invitation.Token));
        accept.StatusCode.Should().Be(HttpStatusCode.OK);
        var workspace = await fixture.ReadAsync<WorkspaceDto>(accept);
        workspace!.Id.Should().Be(fixture.AcmeWorkspaceId);
        workspace.Role.Should().Be(WorkspaceRole.Member);

        var projects = await fixture.SendAsync(HttpMethod.Get, $"api/workspaces/{fixture.AcmeWorkspaceId}/projects", email, fixture.AcmeWorkspaceId);
        projects.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
