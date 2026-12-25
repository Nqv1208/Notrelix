using Notrelix.Infrastructure.Data.Ops.Entities;

namespace Notrelix.Infrastructure.Data.Ops;

/// <summary>
/// How a worker holds a job of <c>ops.export_jobs</c> while it builds the file. The claim marks the row running and reserves on it a storage
/// key that no other claim ever uses; the build then keeps the row locked until it commits. So a build that is alive is never taken for a
/// dead one, however long it takes, and two builds never share a file. When the process or its connection dies the lock goes, the sweep
/// queues the job again, and the next claim deletes the file the row still names.
/// A board import (<c>ops.import_jobs</c>) holds its row the same way while it creates items, but it is never queued again: the sweep closes
/// the one nobody holds.
/// </summary>
internal static class ExportJobClaims
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Locks the job while it still carries this claim's key, whatever its status; null once another claim has it. It waits for the lock
    /// only when this claim's own lost connection or the sweep still holds it.
    /// </summary>
    public static async Task<ExportJobRecord?> LockExportJobAsync(
        this ApplicationDbContext context, Guid jobId, string? claimKey, CancellationToken cancellationToken) =>
        (await context.ExportJobs
            .FromSql($"SELECT * FROM ops.export_jobs WHERE id = {jobId} AND storage_key = {claimKey} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();

    /// <summary>Locks a board import, whatever its status. An import is claimed once, so its id is the claim: only a running one may go on.</summary>
    public static async Task<ImportJobRecord?> LockImportJobAsync(
        this ApplicationDbContext context, Guid jobId, CancellationToken cancellationToken) =>
        (await context.ImportJobs
            .FromSql($"SELECT * FROM ops.import_jobs WHERE id = {jobId} FOR UPDATE")
            .ToListAsync(cancellationToken)).SingleOrDefault();

    /// <summary>Queues again the running jobs nobody works on any more: past the limit and not locked by a build. The key stays on the row for the next claim.</summary>
    public static Task<int> RequeueAbandonedExportJobsAsync(
        this ApplicationDbContext context, string jobType, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var staleBefore = now - StaleAfter;
        return context.Database.ExecuteSqlAsync($"""
            UPDATE ops.export_jobs SET status = 'queued', started_at = NULL, updated_at = {now}
            WHERE id IN (
                SELECT id FROM ops.export_jobs
                WHERE job_type = {jobType} AND status = 'running' AND started_at < {staleBefore}
                LIMIT 100
                FOR UPDATE SKIP LOCKED)
            """, cancellationToken);
    }
}
