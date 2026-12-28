namespace Notrelix.Application.Features.Analytics.Abstractions;

/// <summary>The states of a dashboard file export job (a stored job never holds <see cref="Expired"/>: it is read from the expiry time).</summary>
public static class DashboardExportStatus
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Failed = "failed";
    public const string Expired = "expired";
}

/// <summary>
/// A background export of one dashboard to a file. The job keeps who asked, the dashboard, the state and the storage key of the
/// file; the file holds the figures and lives in object storage, and is deleted when it expires.
/// </summary>
public sealed class DashboardExportJob
{
    public Guid Id { get; init; }
    public Guid WorkspaceId { get; init; }
    public Guid DashboardId { get; init; }
    public Guid RequestedBy { get; init; }
    public string Format { get; init; } = "csv";

    /// <summary>The schedule that asked for this job; null for a file a person asked for by hand. A scheduled file ends with an Inbox notice.</summary>
    public Guid? ScheduleId { get; init; }
    public string Status { get; set; } = DashboardExportStatus.Queued;
    public string? FileName { get; set; }
    public string? StorageKey { get; set; }
    public long SizeBytes { get; set; }
    public string? FailureCode { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>The state as the person sees it: a completed job past its expiry is expired, whether or not the sweep ran yet.</summary>
    public string StatusAt(DateTimeOffset now) =>
        Status == DashboardExportStatus.Completed && (ExpiresAt is null || ExpiresAt <= now) ? DashboardExportStatus.Expired : Status;

    public bool IsDownloadableAt(DateTimeOffset now) => StatusAt(now) == DashboardExportStatus.Completed && StorageKey is not null;
}

public interface IDashboardExportJobs
{
    void Add(DashboardExportJob job);

    /// <summary>The job of this dashboard that this person asked for; null for anyone else's, so it answers like a made-up id.</summary>
    Task<DashboardExportJob?> FindAsync(Guid workspaceId, Guid dashboardId, Guid exportId, Guid requestedBy, CancellationToken cancellationToken);
}
