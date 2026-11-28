using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using Xunit;

namespace TeamFlow.E2E;

[Collection("Browser E2E")]
public sealed class CollaborationWorkflowTests(BrowserFixture fixture) : PageTest
{
    private static readonly byte[] TransparentPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    [Fact]
    public async Task Invitation_acceptance_role_enforcement_and_removal_work_end_to_end()
    {
        var workspace = await fixture.CreateWorkspaceAsync();
        var invitee = await fixture.RegisterUserAsync();
        await using var ownerContext = await fixture.NewContextAsync();
        await using var inviteeContext = await fixture.NewContextAsync();
        var owner = await ownerContext.NewPageAsync();
        var member = await inviteeContext.NewPageAsync();

        await fixture.SignInAsync(owner, "/members");
        await owner.GetByRole(AriaRole.Combobox, new() { Name = "Workspace" }).ClickAsync();
        await owner.GetByRole(AriaRole.Option, new() { Name = $"{workspace.Name} · Owner" }).ClickAsync();
        await Expect(owner).ToHaveURLAsync(new Regex("/$"));
        await owner.GetByRole(AriaRole.Link, new() { Name = "Members", Exact = true }).ClickAsync();
        await Expect(owner).ToHaveURLAsync(new Regex("/members$"));
        await owner.GetByLabel("Email", new() { Exact = true }).FillAsync(invitee.Email);
        await owner.GetByRole(AriaRole.Button, new() { Name = "Invite", Exact = true }).ClickAsync();
        var tokenLocator = owner.Locator(".mud-alert code");
        await Expect(tokenLocator).ToBeVisibleAsync();
        var token = await tokenLocator.InnerTextAsync();
        Assert.False(string.IsNullOrWhiteSpace(token));

        await fixture.SignInAsync(member, $"/accept-invite?token={Uri.EscapeDataString(token)}", invitee.Email, invitee.Password);
        await Expect(member.GetByRole(AriaRole.Heading, new() { Name = "Accept workspace invitation" })).ToBeVisibleAsync();
        await member.GetByRole(AriaRole.Button, new() { Name = "Accept invitation", Exact = true }).ClickAsync();
        await Expect(member).ToHaveURLAsync(new Regex("/$"));
        Assert.Equal(workspace.Id.ToString(), await member.Locator(".mud-appbar").GetAttributeAsync("data-workspace-id"));
        await Expect(member.GetByText(workspace.Slug, new() { Exact = true })).ToBeVisibleAsync();
        await Expect(member.GetByRole(AriaRole.Combobox, new() { Name = "Workspace" })).ToContainTextAsync(workspace.Name);

        var memberSession = await fixture.CreateApiSessionAsync(invitee.Email, invitee.Password);
        await using var memberApi = memberSession.Api;
        var members = await memberApi.GetAsync($"api/workspaces/{workspace.Id}/members", new() { Headers = memberSession.Headers });
        Assert.True(members.Ok, await members.TextAsync());

        await owner.GetByRole(AriaRole.Link, new() { Name = "Projects", Exact = true }).ClickAsync();
        await owner.GetByRole(AriaRole.Link, new() { Name = "Members", Exact = true }).ClickAsync();
        var row = owner.GetByRole(AriaRole.Row).Filter(new() { HasText = invitee.Email });
        await Expect(row).ToBeVisibleAsync();
        await row.GetByRole(AriaRole.Combobox).ClickAsync();
        await owner.GetByRole(AriaRole.Option, new() { Name = "Read only", Exact = true }).ClickAsync();
        await Expect(owner.GetByText("Role updated.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(row).ToContainTextAsync("Read only");

        var deniedWrite = await memberApi.PostAsync("api/projects", new()
        {
            Headers = memberSession.Headers,
            DataObject = new { name = "Read-only write attempt", description = "Must be rejected by workspace role policy" }
        });
        Assert.Equal((int)HttpStatusCode.Forbidden, deniedWrite.Status);

        await row.GetByRole(AriaRole.Button, new() { Name = "Remove member" }).ClickAsync();
        await Expect(row).ToHaveCountAsync(0);
        var removedAccess = await memberApi.GetAsync($"api/workspaces/{workspace.Id}/members", new() { Headers = memberSession.Headers });
        Assert.True(removedAccess.Status is (int)HttpStatusCode.Forbidden or (int)HttpStatusCode.Unauthorized,
            $"Removed member access returned {removedAccess.Status}.");
    }

    [Fact]
    public async Task Password_reset_completes_and_the_old_password_stops_working()
    {
        var user = await fixture.RegisterUserAsync();
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await page.GotoAsync("/login");
        await page.GetByLabel("Email").FillAsync(user.Email);
        await page.GetByRole(AriaRole.Button, new() { Name = "Forgot password?" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Send reset link" }).ClickAsync();
        var resetToken = await page.GetByLabel("Reset token").InputValueAsync();
        Assert.False(string.IsNullOrWhiteSpace(resetToken));
        const string newPassword = "RotatedBrowser!2026";
        await page.GetByLabel("New password", new() { Exact = true }).FillAsync(newPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Update password", Exact = true }).ClickAsync();
        await Expect(page.GetByText("Password updated. Sign in with your new password.", new() { Exact = true })).ToBeVisibleAsync();

        await page.GetByLabel("Password", new() { Exact = true }).FillAsync(newPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex("/$"));

        var api = await fixture.Playwright.APIRequest.NewContextAsync(new() { BaseURL = fixture.ApiBaseUrl });
        await using var apiContext = api;
        var oldPassword = await api.PostAsync("api/auth/login", new() { DataObject = new { email = user.Email, password = user.Password } });
        Assert.Equal((int)HttpStatusCode.Unauthorized, oldPassword.Status);
        var newPasswordLogin = await api.PostAsync("api/auth/login", new() { DataObject = new { email = user.Email, password = newPassword } });
        Assert.True(newPasswordLogin.Ok, await newPasswordLogin.TextAsync());
    }

    [Fact]
    public async Task Private_attachment_uploads_and_downloads_with_identical_content()
    {
        var (project, task) = await fixture.CreateProjectWithTaskAsync();
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.SignInAsync(page, $"/projects/{project.Id}");
        await page.Locator($"[data-task-id='{task.Id}']").ClickAsync();
        await page.GetByRole(AriaRole.Tab, new() { Name = "Attachments" }).ClickAsync();
        await page.Locator("input[type=file]").SetInputFilesAsync(new FilePayload
        {
            Name = "private-proof.png",
            MimeType = "image/png",
            Buffer = TransparentPng
        });
        await Expect(page.GetByText("Attachment uploaded privately.", new() { Exact = true })).ToBeVisibleAsync();
        var attachment = page.GetByText("private-proof.png", new() { Exact = true });
        await Expect(attachment).ToBeVisibleAsync();

        var download = await DownloadAsync(page, () => attachment.ClickAsync());
        Assert.Equal("private-proof.png", download.SuggestedFilename);
        var path = await download.PathAsync();
        Assert.NotNull(path);
        Assert.Equal(TransparentPng, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Background_export_completes_and_downloads_task_csv()
    {
        var user = await fixture.RegisterUserAsync();
        await fixture.CreateWorkspaceAsync(user.Email, user.Password);
        var (project, task) = await fixture.CreateProjectWithTaskAsync(user.Email, user.Password);
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.SignInAsync(page, email: user.Email, password: user.Password);
        await page.GotoAsync($"/exports?projectId={project.Id}");
        var downloads = page.GetByRole(AriaRole.Button, new() { Name = "Download export" });
        var completedBefore = await downloads.CountAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Export workspace tasks" }).ClickAsync();
        await Expect(page.GetByText("Export queued. Processing happens in the background.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(downloads).ToHaveCountAsync(completedBefore + 1, new() { Timeout = 30_000 });

        var download = await DownloadAsync(page, () => downloads.First.ClickAsync());
        Assert.EndsWith(".csv", download.SuggestedFilename);
        var path = await download.PathAsync();
        Assert.NotNull(path);
        var csv = await File.ReadAllTextAsync(path, Encoding.UTF8);
        Assert.Contains(task.Title, csv, StringComparison.Ordinal);
    }

    private static async Task<IDownload> DownloadAsync(IPage page, Func<Task> action)
    {
        var completion = new TaskCompletionSource<IDownload>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnDownload(object? sender, IDownload download) => completion.TrySetResult(download);
        page.Download += OnDownload;
        try
        {
            await action();
            return await completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally
        {
            page.Download -= OnDownload;
        }
    }
}
