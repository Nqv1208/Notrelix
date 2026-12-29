namespace Notrelix.Application.Features.Analytics.Operator;

/// <summary>One metric in one completed week, added up over at least 5 tenants. It names no tenant and no person.</summary>
/// <param name="WeekStart">The Monday (UTC) the week starts on.</param>
/// <param name="Metric">new_members, boards_created, items_created, pages_created, comments_created or attachments_added.</param>
/// <param name="Tenants">How many accounts contributed to the total.</param>
public sealed record UsageTotalDto(DateOnly WeekStart, string Metric, int Tenants, long Total);

/// <summary>
/// Product usage across all tenants, for the platform operator. The last 26 completed weeks, newest first; a week and
/// metric with fewer than 5 tenants is left out. Each call writes an operator audit entry.
/// </summary>
public interface IOperatorUsageTotals
{
    Task<IReadOnlyList<UsageTotalDto>> ReadAsync(CancellationToken cancellationToken);
}
