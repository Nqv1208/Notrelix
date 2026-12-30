using Notrelix.Application.Features.Analytics.Operator;
using Notrelix.Application.Features.Operators.Public.Audit;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Operators;

/// <summary>
/// Reads cross-tenant usage under the <c>notrelix_operator</c> login, which holds no privilege on the analytics tables.
/// The 5-tenant floor is inside the owner-defined function of 058_operator_usage_totals.sql, not here.
/// </summary>
internal sealed class OperatorUsageTotals(ApplicationDbContext context, IOperatorAuditTrail audit, IOperatorChangeCommit commit)
    : IOperatorUsageTotals
{
    // An audit entry needs a target; the totals are one platform-wide report, so it has one fixed id.
    private static readonly Guid ReportId = new("00000000-0000-0000-0000-00000000a024");

    public async Task<IReadOnlyList<UsageTotalDto>> ReadAsync(CancellationToken cancellationToken)
    {
        // Stored before the figures are read, so nobody sees them without an entry.
        audit.Record(new OperatorAuditRecord(
            "analytics.usage.read", "usage-totals", ReportId, null, "Read the cross-tenant usage totals", null, null));
        await commit.CommitAsync(cancellationToken);

        var rows = await context.Database
            .SqlQuery<Row>($"SELECT week_start, metric, tenants, total FROM operators.usage_weekly()")
            .ToListAsync(cancellationToken);

        return rows.Select(r => new UsageTotalDto(r.WeekStart, r.Metric, r.Tenants, r.Total))
            .OrderByDescending(r => r.WeekStart).ThenBy(r => r.Metric, StringComparer.Ordinal)
            .ToList();
    }

    private sealed class Row
    {
        public DateOnly WeekStart { get; set; }
        public string Metric { get; set; } = "";
        public int Tenants { get; set; }
        public long Total { get; set; }
    }
}
