using Notrelix.Application.Features.Analytics.Abstractions;

namespace Notrelix.Application.Features.Analytics.Dashboards.Exports;

/// <summary>What a person reads about an export job. <c>DownloadPath</c> is set only while the file can be downloaded; it is an authorized route, never a public URL.</summary>
public sealed record DashboardExportDto(
    Guid Id,
    string Format,
    string Status,
    string? FileName,
    long SizeBytes,
    string? FailureCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? ExpiresAt,
    string? DownloadPath)
{
    public static DashboardExportDto From(DashboardExportJob job, DateTimeOffset now) => new(
        job.Id,
        job.Format,
        job.StatusAt(now),
        job.FileName,
        job.SizeBytes,
        job.FailureCode,
        job.CreatedAt,
        job.CompletedAt,
        job.ExpiresAt,
        job.IsDownloadableAt(now) ? DashboardExports.PathOf(job) : null);
}

/// <summary>An opened export file for the response.</summary>
public sealed record DashboardExportContentDto(Stream Content, string FileName, string ContentType, long SizeBytes);

public static class DashboardExports
{
    public const string ContentType = "text/csv; charset=utf-8";
    public const string NoAccessFailure = "no-access";
    public const string ErrorFailure = "error";
    public static readonly TimeSpan FileLife = TimeSpan.FromHours(24);

    /// <summary>The id of the file a schedule queues for one recipient at one slot: the same slot never queues a second one (the retry key).</summary>
    public static Guid ScheduledJobId(Guid scheduleId, DateTimeOffset slot, Guid recipient)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"report-schedule:{scheduleId:N}:{slot.UtcTicks}:{recipient:N}"));
        return new Guid(hash.AsSpan(0, 16));
    }

    public static string PathOf(DashboardExportJob job) =>
        $"/api/v1/workspaces/{job.WorkspaceId}/dashboards/{job.DashboardId}/exports/{job.Id}/content";

    /// <summary>Where one build of a job stores its file: under the workspace prefix, apart from attachments. Every call gives a new key, so two builds never share a file.</summary>
    public static string NewStorageKey(Guid accountId, Guid workspaceId, Guid jobId) =>
        $"{accountId:N}/{workspaceId:N}/dashboard-exports/{jobId:N}-{Guid.NewGuid():N}";
}
