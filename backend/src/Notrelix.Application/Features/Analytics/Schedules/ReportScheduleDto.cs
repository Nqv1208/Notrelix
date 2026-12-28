using Notrelix.Domain.Analytics.Schedules;

namespace Notrelix.Application.Features.Analytics.Schedules;

/// <summary>A recurring delivery of one dashboard. It carries who and when, never a figure.</summary>
public sealed record ReportScheduleDto(
    Guid Id,
    Guid DashboardId,
    string Cadence,
    IReadOnlyList<Guid> RecipientUserIds,
    DateTimeOffset NextRunAt,
    DateTimeOffset? LastRunAt,
    DateTimeOffset CreatedAt)
{
    public static ReportScheduleDto From(ReportSchedule s) => new(
        s.Id, s.DashboardId, s.Cadence.ToString().ToLowerInvariant(), s.RecipientUserIds, s.NextRunAt, s.LastRunAt, s.CreatedAt);
}
