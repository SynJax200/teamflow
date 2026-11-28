using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Microsoft.Playwright.Xunit;
using Xunit;

namespace TeamFlow.E2E;

[Collection("Browser E2E")]
public sealed class TeamFlowE2ETests(BrowserFixture fixture) : PageTest
{
    [Fact]
    public async Task Login_returns_to_the_requested_board()
    {
        var (project, task) = await fixture.CreateProjectWithTaskAsync();
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();

        await fixture.SignInAsync(page, $"/projects/{project.Id}");

        await Expect(page).ToHaveURLAsync(new Regex($"/projects/{project.Id}$"));
        await Expect(page.GetByText("Realtime connected", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(TaskCard(page, task.Id)).ToContainTextAsync(task.Title);
    }

    [Fact]
    public async Task Active_workspace_can_be_switched_from_the_header()
    {
        var workspace = await fixture.CreateWorkspaceAsync();
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.SignInAsync(page);

        await page.GetByRole(AriaRole.Combobox, new() { Name = "Workspace" }).ClickAsync();
        await page.GetByRole(AriaRole.Option, new() { Name = $"{workspace.Name} · Owner" }).ClickAsync();

        await Expect(page).ToHaveURLAsync(new Regex("/$"));
        await Expect(page.GetByText("No projects yet. Create one to start your first board.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByText(workspace.Slug, new() { Exact = true })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Primary_project_task_comment_and_sign_out_workflow()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var projectName = $"Browser delivery {suffix}";
        var taskTitle = $"Browser task {suffix}";
        var comment = $"Verified in browser {suffix}";
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.SignInAsync(page);

        await page.GetByRole(AriaRole.Button, new() { Name = "New project" }).ClickAsync();
        await page.GetByLabel("Name", new() { Exact = true }).FillAsync(projectName);
        await page.GetByLabel("Description", new() { Exact = true }).FillAsync("Created by the end-to-end workflow");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create", Exact = true }).ClickAsync();
        var projectCard = page.Locator("[data-project-id]").Filter(new() { HasText = projectName });
        await Expect(projectCard).ToBeVisibleAsync();
        await projectCard.GetByRole(AriaRole.Link, new() { Name = "Open board" }).ClickAsync();
        await page.WaitForURLAsync(url => new Uri(url).AbsolutePath.StartsWith("/projects/", StringComparison.Ordinal));

        await page.GetByRole(AriaRole.Button, new() { Name = "New task" }).ClickAsync();
        await page.GetByLabel("Task title").FillAsync(taskTitle);
        await page.GetByLabel("Description", new() { Exact = true }).FillAsync("Created, moved and discussed in the browser");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create task" }).ClickAsync();
        var taskCard = page.Locator("[data-task-id]").Filter(new() { HasText = taskTitle });
        await Expect(taskCard).ToHaveAttributeAsync("draggable", "true");
        await taskCard.DragToAsync(page.Locator("[data-status='InProgress']"));
        await Expect(page.Locator("[data-status='InProgress'] [data-task-id]").Filter(new() { HasText = taskTitle })).ToBeVisibleAsync();

        await taskCard.ClickAsync();
        await page.GetByLabel("Add a comment").FillAsync(comment);
        await page.GetByRole(AriaRole.Button, new() { Name = "Post comment" }).ClickAsync();
        await Expect(page.GetByText(comment, new() { Exact = true })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Close task details" }).ClickAsync();

        await page.GetByRole(AriaRole.Button, new() { Name = "Account menu" }).ClickAsync();
        await page.GetByRole(AriaRole.Menuitem, new() { Name = "Sign out" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex("/login$"));
    }

    [Fact]
    public async Task Project_details_can_be_edited_from_the_project_list()
    {
        var (project, _) = await fixture.CreateProjectWithTaskAsync();
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();
        await fixture.SignInAsync(page);

        var card = page.Locator($"[data-project-id='{project.Id}']");
        await card.GetByRole(AriaRole.Button, new() { Name = "Edit project" }).ClickAsync();
        await card.GetByLabel("Project name").FillAsync("Edited delivery plan");
        await card.GetByLabel("Project description").FillAsync("Updated through the browser");
        await card.GetByRole(AriaRole.Button, new() { Name = "Save project" }).ClickAsync();

        await Expect(page.GetByText("Project updated.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(card).ToContainTextAsync("Edited delivery plan");
        await Expect(card).ToContainTextAsync("Updated through the browser");
    }

    [Theory]
    [InlineData("//external.example")]
    [InlineData("https://external.example")]
    public async Task Login_rejects_external_return_urls(string returnUrl)
    {
        await using var context = await fixture.NewContextAsync();
        var page = await context.NewPageAsync();

        await fixture.SignInAsync(page, returnUrl);

        await Expect(page).ToHaveURLAsync(new Regex("/$"));
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Projects" })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Realtime_task_edit_visible_in_a_second_browser()
    {
        var (project, task) = await fixture.CreateProjectWithTaskAsync();
        await using var firstContext = await fixture.NewContextAsync();
        await using var secondContext = await fixture.NewContextAsync();
        var first = await firstContext.NewPageAsync();
        var second = await secondContext.NewPageAsync();
        await fixture.SignInAsync(first, $"/projects/{project.Id}");
        await fixture.SignInAsync(second, $"/projects/{project.Id}");
        await Expect(second.GetByText("Realtime connected", new() { Exact = true })).ToBeVisibleAsync();

        await OpenEditorAsync(first, task.Id);
        await first.GetByLabel("Task title").FillAsync("Updated through the first browser");
        await first.GetByRole(AriaRole.Button, new() { Name = "Save task" }).ClickAsync();
        await Expect(first.GetByText("Task saved.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(TaskCard(second, task.Id)).ToContainTextAsync("Updated through the first browser");
    }

    [Fact]
    public async Task Stale_task_edit_returns_conflict_and_keeps_the_saved_title()
    {
        var (project, task) = await fixture.CreateProjectWithTaskAsync();
        await using var firstContext = await fixture.NewContextAsync();
        await using var secondContext = await fixture.NewContextAsync();
        var first = await firstContext.NewPageAsync();
        var second = await secondContext.NewPageAsync();
        await fixture.SignInAsync(first, $"/projects/{project.Id}");
        await fixture.SignInAsync(second, $"/projects/{project.Id}");
        await OpenEditorAsync(first, task.Id);
        await OpenEditorAsync(second, task.Id);

        await first.GetByLabel("Task title").FillAsync("Winning concurrent title");
        await first.GetByRole(AriaRole.Button, new() { Name = "Save task" }).ClickAsync();
        await Expect(first.GetByText("Task saved.", new() { Exact = true })).ToBeVisibleAsync();
        await second.GetByLabel("Task title").FillAsync("Losing stale title");
        await second.GetByRole(AriaRole.Button, new() { Name = "Save task" }).ClickAsync();

        await Expect(second.GetByText("The resource changed before your update completed. Refresh and try again.", new() { Exact = true })).ToBeVisibleAsync();
        await second.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await second.GetByRole(AriaRole.Button, new() { Name = "Close task details" }).ClickAsync();
        await OpenEditorAsync(second, task.Id);
        await Expect(second.GetByLabel("Task title")).ToHaveValueAsync("Winning concurrent title");
    }

    [Fact]
    public async Task Kanban_pointer_drag_updates_another_browser_and_rolls_back_conflicts()
    {
        var (project, task) = await fixture.CreateProjectWithTaskAsync();
        await using var firstContext = await fixture.NewContextAsync();
        await using var secondContext = await fixture.NewContextAsync();
        var first = await firstContext.NewPageAsync();
        var second = await secondContext.NewPageAsync();
        await fixture.SignInAsync(first, $"/projects/{project.Id}");
        await fixture.SignInAsync(second, $"/projects/{project.Id}");
        await Expect(second.GetByText("Realtime connected", new() { Exact = true })).ToBeVisibleAsync();

        await Expect(TaskCard(first, task.Id)).ToHaveAttributeAsync("draggable", "true");
        await TaskCard(first, task.Id).DragToAsync(first.Locator("[data-status='InProgress']"));
        await Expect(first.Locator("[data-status='InProgress'] [data-task-id='" + task.Id + "']")).ToBeVisibleAsync();
        await Expect(second.Locator("[data-status='InProgress'] [data-task-id='" + task.Id + "']")).ToBeVisibleAsync();

        await second.RouteAsync("**/api/tasks/*/move", route => route.FulfillAsync(new()
        {
            Status = 409,
            ContentType = "application/problem+json",
            Body = """{"title":"Concurrent update","status":409,"detail":"Injected move conflict"}"""
        }));
        await TaskCard(second, task.Id).DragToAsync(second.Locator("[data-status='Done']"));
        await Expect(second.GetByText("Move rolled back: Injected move conflict", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(second.Locator("[data-status='InProgress'] [data-task-id='" + task.Id + "']")).ToBeVisibleAsync();
        await Expect(second.Locator("[data-status='Done'] [data-task-id='" + task.Id + "']")).ToHaveCountAsync(0);
        await second.UnrouteAsync("**/api/tasks/*/move");
    }

    private static ILocator TaskCard(IPage page, Guid taskId) => page.Locator($"[data-task-id='{taskId}']");

    private async Task OpenEditorAsync(IPage page, Guid taskId)
    {
        await TaskCard(page, taskId).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Edit task" }).ClickAsync();
        await Expect(page.GetByLabel("Task title")).ToBeVisibleAsync();
    }
}
