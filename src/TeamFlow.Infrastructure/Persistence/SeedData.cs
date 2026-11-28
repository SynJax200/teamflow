using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Identity;

namespace TeamFlow.Infrastructure.Persistence;

public static class SeedData
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        if (!configuration.GetValue("Seed:Enabled", false))
            return;

        var db = services.GetRequiredService<TeamFlowDbContext>();
        var users = services.GetRequiredService<UserManager<AppUser>>();
        var password = configuration["Seed:Password"] ?? "LocalDevOnly!123";

        var alice = await EnsureUserAsync(users, "alice@teamflow.dev", "Alice Owner", password);
        var bob = await EnsureUserAsync(users, "bob@teamflow.dev", "Bob Member", password);
        var dave = await EnsureUserAsync(users, "dave@teamflow.dev", "Dave Reader", password);
        var charlie = await EnsureUserAsync(users, "charlie@teamflow.dev", "Charlie Other", password);

        var acme = await EnsureWorkspaceAsync(db, "Acme Delivery", "acme", cancellationToken);
        var other = await EnsureWorkspaceAsync(db, "Other Workspace", "other", cancellationToken);

        await EnsureMembershipAsync(db, acme.Id, alice.Id, WorkspaceRole.Owner, cancellationToken);
        await EnsureMembershipAsync(db, acme.Id, bob.Id, WorkspaceRole.Member, cancellationToken);
        await EnsureMembershipAsync(db, acme.Id, dave.Id, WorkspaceRole.ReadOnly, cancellationToken);
        await EnsureMembershipAsync(db, other.Id, charlie.Id, WorkspaceRole.Owner, cancellationToken);

        if (!await db.Projects.IgnoreQueryFilters().AnyAsync(x => x.WorkspaceId == acme.Id, cancellationToken))
        {
            var project = new Project(acme.Id, "Website launch", "TeamFlow portfolio launch project");
            db.Projects.Add(project);
            db.Tasks.AddRange(
                new TaskItem(acme.Id, project.Id, "Design workspace shell", "Create responsive navigation and workspace selector", TaskPriority.High, 1000),
                new TaskItem(acme.Id, project.Id, "Implement tenant isolation", "Prove cross-tenant reads and writes are denied", TaskPriority.Critical, 2000),
                new TaskItem(acme.Id, project.Id, "Record demo", "Prepare the final assessment walkthrough", TaskPriority.Medium, 1000));
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static async Task<AppUser> EnsureUserAsync(UserManager<AppUser> manager, string email, string displayName, string password)
    {
        var user = await manager.FindByEmailAsync(email);
        if (user is not null)
            return user;
        user = new AppUser { Email = email, UserName = email, DisplayName = displayName, EmailConfirmed = true };
        var result = await manager.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException($"Unable to seed user {email}: {string.Join(", ", result.Errors.Select(x => x.Description))}");
        return user;
    }

    private static async Task<Workspace> EnsureWorkspaceAsync(TeamFlowDbContext db, string name, string slug, CancellationToken cancellationToken)
    {
        var workspace = await db.Workspaces.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Slug == slug, cancellationToken);
        if (workspace is not null)
            return workspace;
        workspace = new Workspace(name, slug);
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync(cancellationToken);
        return workspace;
    }

    private static async Task EnsureMembershipAsync(TeamFlowDbContext db, Guid workspaceId, Guid userId, WorkspaceRole role, CancellationToken cancellationToken)
    {
        var exists = await db.Memberships.IgnoreQueryFilters().AnyAsync(x => x.WorkspaceId == workspaceId && x.UserId == userId, cancellationToken);
        if (!exists)
            db.Memberships.Add(new Membership(workspaceId, userId, role));
        await db.SaveChangesAsync(cancellationToken);
    }
}
