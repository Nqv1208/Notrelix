using System.Text.Json;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Infrastructure.Data.Ops.Entities;

namespace Notrelix.Infrastructure.Data.Ops;

/// <summary>
/// The dashboard file export jobs of the Ops schema (<c>ops.export_jobs</c>, job type <see cref="JobType"/>), read and written for the
/// Analytics export use case. Rows are scoped to a workspace by row-level security; the worker reaches every workspace under the
/// explicit system context. The file name and size live in the options document, the failure code in the error column.
/// </summary>
internal sealed class DashboardExportJobs(ApplicationDbContext context) : IDashboardExportJobs
{
    public const string JobType = "dashboard-csv";
    public const string SourceKind = "analytics.dashboard";

    public void Add(DashboardExportJob job) => AddTo(context, job);

    /// <summary>Queues a job on a context; the worker uses it for the files a schedule asks for.</summary>
    internal static void AddTo(ApplicationDbContext context, DashboardExportJob job)
    {
        var row = ExportJobRecord.Create(job.Id, job.WorkspaceId, JobType, job.Status, job.Format, Options(job), "{}", job.CreatedAt);
        row.SourceResourceType = SourceKind;
        row.SourceResourceId = job.DashboardId;
        row.RequestedByUserId = job.RequestedBy;
        context.ExportJobs.Add(row);
    }

    public async Task<DashboardExportJob?> FindAsync(Guid workspaceId, Guid dashboardId, Guid exportId, Guid requestedBy, CancellationToken cancellationToken)
    {
        var row = await context.ExportJobs.AsNoTracking().FirstOrDefaultAsync(
            j => j.Id == exportId && j.WorkspaceId == workspaceId && j.JobType == JobType && j.SourceResourceId == dashboardId
                 && j.RequestedByUserId == requestedBy,
            cancellationToken);
        return row is null ? null : From(row);
    }

    public static string Options(DashboardExportJob job) =>
        JsonSerializer.Serialize(new { fileName = job.FileName, size = job.SizeBytes, scheduleId = job.ScheduleId });

    public static DashboardExportJob From(ExportJobRecord r)
    {
        using var options = JsonDocument.Parse(r.OptionsJson);
        return new DashboardExportJob
        {
            Id = r.Id,
            WorkspaceId = r.WorkspaceId,
            DashboardId = r.SourceResourceId ?? Guid.Empty,
            RequestedBy = r.RequestedByUserId ?? Guid.Empty,
            Format = r.Format,
            Status = r.Status,
            FileName = options.RootElement.TryGetProperty("fileName", out var name) ? name.GetString() : null,
            SizeBytes = options.RootElement.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0,
            ScheduleId = options.RootElement.TryGetProperty("scheduleId", out var schedule) && schedule.ValueKind == JsonValueKind.String && schedule.TryGetGuid(out var scheduleId) ? scheduleId : null,
            StorageKey = r.StorageKey,
            FailureCode = r.ErrorMessage,
            CreatedAt = r.CreatedAt,
            StartedAt = r.StartedAt,
            CompletedAt = r.CompletedAt,
            ExpiresAt = r.ExpiresAt,
        };
    }
}
