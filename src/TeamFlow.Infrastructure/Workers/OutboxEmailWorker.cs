using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TeamFlow.Domain;
using TeamFlow.Infrastructure.Notifications;
using TeamFlow.Infrastructure.Persistence;

namespace TeamFlow.Infrastructure.Workers;

public sealed class OutboxEmailWorker(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<OutboxEmailWorker> logger) : BackgroundService
{
    private readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(
        Math.Clamp(configuration.GetValue("EmailOutbox:PollIntervalSeconds", 5), 1, 60));
    private readonly int _batchSize = Math.Clamp(configuration.GetValue("EmailOutbox:BatchSize", 20), 1, 100);
    private readonly int _maxAttempts = Math.Clamp(configuration.GetValue("EmailOutbox:MaxAttempts", 5), 1, 20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<TeamFlowDbContext>();
                var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                var now = DateTime.UtcNow;
                var staleBefore = now.AddMinutes(-10);
                var batch = await db.OutboxEmails.IgnoreQueryFilters()
                    .Where(x =>
                        (x.Status == OutboxEmailStatus.Pending && x.NextAttemptAt <= now) ||
                        (x.Status == OutboxEmailStatus.Processing && x.ProcessingStartedAt <= staleBefore))
                    .OrderBy(x => x.CreatedAt)
                    .Take(_batchSize)
                    .ToListAsync(stoppingToken);

                foreach (var email in batch)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    if (!email.TryStart(DateTime.UtcNow))
                        continue;
                    try
                    {
                        await db.SaveChangesAsync(stoppingToken);
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        db.Entry(email).State = EntityState.Detached;
                        continue;
                    }

                    try
                    {
                        var messageId = await sender.SendAsync(email.ToEmail, email.Subject, email.Body, stoppingToken);
                        email.Complete(DateTime.UtcNow);
                        logger.LogInformation("Outbox email {EmailId} delivered as {MessageId}", email.Id, messageId);
                    }
                    catch (Exception exception)
                    {
                        email.Fail(exception.Message, DateTime.UtcNow, _maxAttempts);
                        logger.LogWarning(exception, "Outbox email {EmailId} delivery failed on attempt {AttemptCount}", email.Id, email.AttemptCount);
                    }

                    try
                    {
                        await db.SaveChangesAsync(stoppingToken);
                    }
                    catch (DbUpdateConcurrencyException exception)
                    {
                        logger.LogWarning(exception, "Outbox email {EmailId} was claimed by another worker", email.Id);
                        db.Entry(email).State = EntityState.Detached;
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Outbox email polling failed");
            }

            await Task.Delay(_pollInterval, stoppingToken);
        }
    }
}
