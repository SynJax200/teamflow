using Microsoft.EntityFrameworkCore;
using TeamFlow.Domain;

namespace TeamFlow.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Workspace> Workspaces { get; }
    DbSet<Membership> Memberships { get; }
    DbSet<Project> Projects { get; }
    DbSet<TaskItem> Tasks { get; }
    DbSet<Comment> Comments { get; }
    DbSet<Attachment> Attachments { get; }
    DbSet<ActivityLog> ActivityLogs { get; }
    DbSet<Invitation> Invitations { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<ExportJob> ExportJobs { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<OutboxEmail> OutboxEmails { get; }
    DbSet<SecurityEvent> SecurityEvents { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
