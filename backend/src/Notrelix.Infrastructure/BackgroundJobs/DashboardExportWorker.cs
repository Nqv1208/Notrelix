using System.Text.Json;
using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Exports;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Schedules;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Notifications;
using Notrelix.Infrastructure.Data.Ops;
using Notrelix.Infrastructure.Data.Ops.Entities;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Builds the queued dashboard file exports and removes the files that expired. One job at a time, claimed with
/// <c>FOR UPDATE SKIP LOCKED</c> so several instances never build the same file. The build runs under the explicit system (worker)
/// context for the person who asked: it checks that they still are an active member and opens the dashboard exactly as their screen
/// does (the same visibility, no board they may not read), writes the file through the platform object storage and records its name
/// and size. A failure stores no file and ends the job as failed with a code; the file of a completed export is deleted after 24 hours.
/// </summary>
internal sealed class DashboardExportRunner(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    IStorageService storage,
    DashboardOpener opener,
    IWorkspaceMemberFacts members,
    IDateTimeProvider clock,
    ILogger<DashboardExportRunner> logger)
{
    private static readonly SystemOperationReason Reason =
        new("Analytics", "Build the file of a dashboard for the member who asked, and remove expired export files");

    private static readonly TimeSpan StaleRunning = TimeSpan.FromMinutes(15);

    /// <returns>True when a job was run, so the caller looks for the next one at once.</returns>
    public async Task<bool> RunNextAsync(CancellationToken cancellationToken)
    {
        ExportJobRecord? row;
        using (new SystemContextScope(tenant, logger, "dashboard-export.claim", Reason))
        {
            await using var claim = await context.Database.BeginTransactionAsync(cancellationToken);
            await rls.ApplyAsync(cancellationToken);
            row = (await context.ExportJobs
                .FromSql($"""
                    SELECT * FROM ops.export_jobs
                    WHERE status = {DashboardExportStatus.Queued} AND job_type = {DashboardExportJobs.JobType}
                    ORDER BY created_at
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                    """)
                .ToListAsync(cancellationToken)).SingleOrDefault();
            if (row is null)
            {
                await claim.RollbackAsync(cancellationToken);
                return false;
            }

            var now = clock.UtcNow;
            row.Status = DashboardExportStatus.Running;
            row.StartedAt = now;
            row.UpdatedAt = now;
            await context.SaveChangesAsync(cancellationToken);
            await claim.CommitAsync(cancellationToken);
        }

        var job = DashboardExportJobs.From(row);
        context.ChangeTracker.Clear();
        try
        {
            await BuildAsync(job, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Dashboard export {JobId} failed", job.Id);
            context.ChangeTracker.Clear();
            await FailAsync(job.Id, DashboardExports.ErrorFailure, cancellationToken);
        }

        return true;
    }

    private async Task BuildAsync(DashboardExportJob job, CancellationToken cancellationToken)
    {
        string? key = null;
        using var system = new SystemContextScope(tenant, logger, "dashboard-export.build", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        try
        {
            var requester = await members.FindAsync(job.WorkspaceId, job.RequestedBy, cancellationToken);
            Notrelix.Application.Features.Analytics.Dashboards.DTOs.DashboardDetailDto? dashboard = null;
            if (requester is { IsActive: true })
            {
                try
                {
                    dashboard = (await opener.OpenAsync(job.WorkspaceId, job.DashboardId, job.RequestedBy, cancellationToken)).Data;
                }
                catch (NotFoundException)
                {
                    // The dashboard is gone, or no longer the requester's to open: no file, no detail about which.
                }
            }

            var now = clock.UtcNow;
            var row = await context.ExportJobs.FirstAsync(j => j.Id == job.Id, cancellationToken);
            if (dashboard is null)
            {
                row.Status = DashboardExportStatus.Failed;
                row.ErrorMessage = DashboardExports.NoAccessFailure;
                row.CompletedAt = now;
                row.UpdatedAt = now;
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            var accountId = await context.Dashboards.Where(d => d.Id == job.DashboardId).Select(d => d.AccountId).FirstAsync(cancellationToken);
            var bytes = DashboardCsv.Compose(dashboard);
            key = DashboardExports.StorageKey(job, accountId);
            using (var file = new MemoryStream(bytes))
                await storage.WriteAsync(key, file, DashboardExports.ContentType, cancellationToken);

            job.FileName = DashboardCsv.FileNameOf(dashboard);
            job.SizeBytes = bytes.Length;
            row.Status = DashboardExportStatus.Completed;
            row.StorageKey = key;
            row.StorageProvider = "local";
            row.OptionsJson = DashboardExportJobs.Options(job);
            row.CompletedAt = now;
            row.ExpiresAt = now + DashboardExports.FileLife;
            row.UpdatedAt = now;
            if (job.ScheduleId is not null)
                NotifyScheduledFile(job, accountId, dashboard, now);
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            // The file is stored before the row commits; if the commit does not happen the file would be an orphan, so it goes.
            if (key is not null)
                await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }
    }

    /// <summary>The Inbox notice of a scheduled file: it names the dashboard and opens it; the recipient reads it as their own screen shows it. One notice per job, so a retry sends no second one.</summary>
    private void NotifyScheduledFile(
        DashboardExportJob job, Guid accountId, Notrelix.Application.Features.Analytics.Dashboards.DTOs.DashboardDetailDto dashboard, DateTimeOffset now)
    {
        var item = NotificationItemRecord.Create(
            accountId: accountId, workspaceId: job.WorkspaceId, sourceContext: "analytics",
            notificationType: NotificationTypes.ExportReadyProducedType, severity: NotificationSeverity.Info,
            title: $"Your scheduled report “{dashboard.Name}” is ready", createdAt: now,
            body: "A new snapshot of the dashboard was cut for you. It shows what you may read, and the file stays available for 24 hours.",
            resourceType: DashboardExportJobs.SourceKind, resourceId: job.DashboardId,
            actionUrl: $"/workspaces/{job.WorkspaceId}/reports?report={job.DashboardId}",
            dataJson: JsonDocument.Parse(JsonSerializer.Serialize(new { downloadPath = DashboardExports.PathOf(job) })),
            deduplicationKey: $"{NotificationTypes.ExportReadyProducedType}:{job.Id:N}:{job.RequestedBy}", expiresAt: now + DashboardExports.FileLife);
        context.NotificationItems.Add(item);
        context.NotificationRecipients.Add(NotificationRecipientRecord.Create(
            accountId: accountId, notificationId: item.Id, workspaceId: job.WorkspaceId, recipientUserId: job.RequestedBy, createdAt: now));
    }

    /// <summary>
    /// Takes every schedule whose slot has come (<c>FOR UPDATE SKIP LOCKED</c>, so several instances never take one twice) and queues one
    /// file job per recipient, asked for by that recipient. The job id is made from the schedule, the slot and the recipient, so the same
    /// slot can never queue a second file for the same person. The schedule then moves to the first slot after now; a long stop replays
    /// no missed slot. Whether a recipient may still read the dashboard is decided when the file is built, not here.
    /// </summary>
    /// <returns>The number of file jobs queued.</returns>
    public async Task<int> QueueDueSchedulesAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        using var system = new SystemContextScope(tenant, logger, "report-schedule.queue", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var due = await context.ReportSchedules
            .FromSql($"""
                SELECT * FROM reporting.report_schedules
                WHERE next_run_at <= {now}
                ORDER BY next_run_at
                LIMIT 50
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
        if (due.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return 0;
        }

        var queued = 0;
        foreach (var schedule in due)
        {
            var active = await context.Dashboards.AnyAsync(d => d.Id == schedule.DashboardId && d.Status == DashboardStatus.Active, cancellationToken);
            if (active)
            {
                foreach (var recipient in schedule.RecipientUserIds)
                {
                    var id = DashboardExports.ScheduledJobId(schedule.Id, schedule.NextRunAt, recipient);
                    if (await context.ExportJobs.AnyAsync(j => j.Id == id, cancellationToken)) continue;
                    DashboardExportJobs.AddTo(context, new DashboardExportJob
                    {
                        Id = id,
                        WorkspaceId = schedule.WorkspaceId,
                        DashboardId = schedule.DashboardId,
                        RequestedBy = recipient,
                        ScheduleId = schedule.Id,
                        CreatedAt = now,
                    });
                    queued++;
                }
            }

            schedule.TakeSlot(now);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return queued;
    }

    private async Task FailAsync(Guid jobId, string code, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "dashboard-export.fail", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var row = await context.ExportJobs.FirstOrDefaultAsync(j => j.Id == jobId && j.JobType == DashboardExportJobs.JobType, cancellationToken);
        if (row is null || row.Status != DashboardExportStatus.Running)
        {
            await transaction.RollbackAsync(cancellationToken);
            return;
        }

        var now = clock.UtcNow;
        row.Status = DashboardExportStatus.Failed;
        row.ErrorMessage = code;
        row.CompletedAt = now;
        row.UpdatedAt = now;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
    }

    /// <summary>Deletes the files of exports past their 24 hours and queues again the jobs a stopped process left running.</summary>
    public async Task SweepAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        using var system = new SystemContextScope(tenant, logger, "dashboard-export.sweep", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var expired = await context.ExportJobs
            .Where(j => j.JobType == DashboardExportJobs.JobType && j.Status == DashboardExportStatus.Completed && j.ExpiresAt != null && j.ExpiresAt <= now)
            .OrderBy(j => j.ExpiresAt)
            .Take(100)
            .ToListAsync(cancellationToken);
        foreach (var row in expired)
        {
            if (row.StorageKey is not null)
                await storage.DeleteAsync(row.StorageKey, cancellationToken);
            row.Status = DashboardExportStatus.Expired;
            row.StorageKey = null;
            row.UpdatedAt = now;
        }

        var staleBefore = now - StaleRunning;
        var stale = await context.ExportJobs
            .Where(j => j.JobType == DashboardExportJobs.JobType && j.Status == DashboardExportStatus.Running && j.StartedAt != null && j.StartedAt < staleBefore)
            .Take(100)
            .ToListAsync(cancellationToken);
        foreach (var row in stale)
        {
            row.Status = DashboardExportStatus.Queued;
            row.StartedAt = null;
            row.UpdatedAt = now;
        }

        if (expired.Count + stale.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return;
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

/// <summary>Hosted loop of <see cref="DashboardExportRunner"/>: takes queued exports one at a time, each in its own worker scope.</summary>
internal sealed class DashboardExportService(IServiceScopeFactory scopeFactory, ILogger<DashboardExportService> logger) : BackgroundService
{
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SweepEvery = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SchedulePassEvery = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lastSweep = DateTimeOffset.MinValue;
        var lastSchedulePass = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            var ran = false;
            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var runner = scope.ServiceProvider.GetRequiredService<DashboardExportRunner>();
                if (DateTimeOffset.UtcNow - lastSchedulePass > SchedulePassEvery)
                {
                    lastSchedulePass = DateTimeOffset.UtcNow;
                    await runner.QueueDueSchedulesAsync(stoppingToken);
                }

                ran = await runner.RunNextAsync(stoppingToken);
                if (!ran && DateTimeOffset.UtcNow - lastSweep > SweepEvery)
                {
                    await runner.SweepAsync(stoppingToken);
                    lastSweep = DateTimeOffset.UtcNow;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError(ex, "Dashboard export pass failed"); }

            if (ran) continue;
            try { await Task.Delay(Idle, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
