using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TeamFlow.Application.Abstractions;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Identity;
using TeamFlow.Infrastructure.Storage;

namespace TeamFlow.Infrastructure.Persistence;

public sealed class TeamFlowDbContext : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>, IAppDbContext, IDataProtectionKeyContext
{
    private readonly ITenantContext _tenantContext;

    public TeamFlowDbContext(DbContextOptions<TeamFlowDbContext> options, ITenantContext tenantContext)
        : base(options)
    {
        _tenantContext = tenantContext;
    }

    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OutboxEmail> OutboxEmails => Set<OutboxEmail>();
    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();
    public DbSet<StoredFileContent> FileContents => Set<StoredFileContent>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Workspace>(entity => entity.HasQueryFilter(x => !x.IsDeleted));
        builder.Entity<RefreshToken>(entity => entity.HasQueryFilter(x => !x.IsDeleted));
        ApplyTenantFilter(builder.Entity<Membership>());
        ApplyTenantFilter(builder.Entity<Project>());
        ApplyTenantFilter(builder.Entity<TaskItem>());
        ApplyTenantFilter(builder.Entity<Comment>());
        ApplyTenantFilter(builder.Entity<Attachment>());
        ApplyTenantFilter(builder.Entity<ActivityLog>());
        ApplyTenantFilter(builder.Entity<Invitation>());
        ApplyTenantFilter(builder.Entity<ExportJob>());
        ApplyTenantFilter(builder.Entity<Notification>());

        builder.ApplyConfigurationsFromAssembly(typeof(TeamFlowDbContext).Assembly);
    }

    private void ApplyTenantFilter<TEntity>(EntityTypeBuilder<TEntity> builder)
        where TEntity : Entity, ITenantOwned
    {
        builder.HasQueryFilter(entity =>
            !entity.IsDeleted &&
            (!_tenantContext.WorkspaceId.HasValue || entity.WorkspaceId == _tenantContext.WorkspaceId));
    }
}
