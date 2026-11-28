using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using Xunit;

namespace TeamFlow.E2E;

[Collection("Browser E2E")]
public sealed class DemoCaptureTests(BrowserFixture fixture) : PageTest
{
    [Fact]
    public async Task Capture_verified_product_workflow()
    {
        var user = await fixture.RegisterUserAsync();
        await fixture.CreateWorkspaceAsync(user.Email, user.Password);
        var (project, task) = await fixture.CreateProjectWithTaskAsync(user.Email, user.Password);
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("TEAMFLOW_E2E_EVIDENCE_DIR")
            ?? Path.Combine("artifacts", "evidence", "demo"));
        Directory.CreateDirectory(evidence);
        var context = await fixture.NewContextAsync(options =>
        {
            options.ViewportSize = new ViewportSize { Width = 1440, Height = 900 };
            options.RecordVideoDir = evidence;
            options.RecordVideoSize = new RecordVideoSize { Width = 1440, Height = 900 };
        });
        var page = await context.NewPageAsync();
        try
        {
            await fixture.SignInAsync(page, email: user.Email, password: user.Password);
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Projects" })).ToBeVisibleAsync();
            await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, "01-projects.png"), FullPage = true });
            await page.WaitForTimeoutAsync(1200);

            await page.GotoAsync($"/projects/{project.Id}");
            await Expect(page.GetByText("Realtime connected", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(page.Locator($"[data-task-id='{task.Id}']")).ToBeVisibleAsync();
            await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, "02-kanban-board.png"), FullPage = true });
            await page.WaitForTimeoutAsync(1200);

            await page.Locator($"[data-task-id='{task.Id}']").DragToAsync(page.Locator("[data-status='InProgress']"));
            await Expect(page.Locator($"[data-status='InProgress'] [data-task-id='{task.Id}']")).ToBeVisibleAsync();
            await page.Locator($"[data-task-id='{task.Id}']").ClickAsync();
            await page.GetByLabel("Add a comment").FillAsync("Demo evidence: tenant-safe collaboration is working.");
            await page.GetByRole(AriaRole.Button, new() { Name = "Post comment" }).ClickAsync();
            await Expect(page.GetByText("Demo evidence: tenant-safe collaboration is working.", new() { Exact = true })).ToBeVisibleAsync();
            await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, "03-task-collaboration.png"), FullPage = true });
            await page.WaitForTimeoutAsync(1200);
            await page.GetByRole(AriaRole.Button, new() { Name = "Close task details" }).ClickAsync();

            await page.GotoAsync("/activity");
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Activity history" })).ToBeVisibleAsync();
            await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, "04-activity-audit.png"), FullPage = true });
            await page.WaitForTimeoutAsync(1200);

            await page.GotoAsync($"/exports?projectId={project.Id}");
            var downloads = page.GetByRole(AriaRole.Button, new() { Name = "Download export" });
            var before = await downloads.CountAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Export workspace tasks" }).ClickAsync();
            await Expect(downloads).ToHaveCountAsync(before + 1, new() { Timeout = 30_000 });
            await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, "05-background-export.png"), FullPage = true });
            await page.WaitForTimeoutAsync(1200);

            await page.GetByRole(AriaRole.Button, new() { Name = "Account menu" }).ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Sign out" }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new Regex("/login$"));
        }
        finally
        {
            await context.CloseAsync();
        }

        var video = page.Video;
        Assert.NotNull(video);
        await video.SaveAsAsync(Path.Combine(evidence, "teamflow-demo.webm"));

        await using var loginContext = await fixture.NewContextAsync(options =>
        {
            options.ViewportSize = new ViewportSize { Width = 1440, Height = 900 };
        });
        var loginPage = await loginContext.NewPageAsync();
        await loginPage.GotoAsync("/login");
        await Expect(loginPage.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true })).ToBeVisibleAsync();
        await Expect(loginPage.GetByLabel("Email")).ToHaveValueAsync(string.Empty);
        await Expect(loginPage.GetByLabel("Password")).ToHaveValueAsync(string.Empty);
        await loginPage.EvaluateAsync("() => document.activeElement?.blur()");
        await loginPage.ScreenshotAsync(new() { Path = Path.Combine(evidence, "06-production-login.png"), FullPage = true });
    }
}
