using Notrelix.Application.Features.Automation.Operator;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Operators;

/// <summary>
/// Reads the health of Automation under the <c>notrelix_operator</c> login, which holds no privilege on the automation
/// tables. It calls the owner-defined function of 056_automation_health.sql.
/// </summary>
internal sealed class OperatorAutomationHealth(ApplicationDbContext context, IDateTimeProvider clock) : IOperatorAutomationHealth
{
    private static readonly string[] Patterns = AutomationStopCodes.Patterns.Select(p => p.Pattern).ToArray();
    private static readonly string[] Codes = AutomationStopCodes.Patterns.Select(p => p.Code).ToArray();

    public async Task<AutomationHealthDto> GetAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var since = now - AutomationBacklogPolicy.OutcomeWindow;
        var rows = await context.Database
            .SqlQuery<Row>($"SELECT kind, code, total, oldest_at FROM operators.automation_health({since}, {Patterns}, {Codes})")
            .ToListAsync(cancellationToken);

        var queued = rows.SingleOrDefault(r => r.Kind == "Queued");
        var running = rows.SingleOrDefault(r => r.Kind == "Running");
        var queuedAge = AutomationBacklogPolicy.AgeOf(queued?.OldestAt, now);
        var runningAge = AutomationBacklogPolicy.AgeOf(running?.OldestAt, now);

        return new AutomationHealthDto(
            AutomationBacklogPolicy.StateOf(queuedAge > runningAge ? queuedAge : runningAge).ToString(),
            queued?.Total ?? 0,
            (long)queuedAge.TotalSeconds,
            running?.Total ?? 0,
            (long)runningAge.TotalSeconds,
            rows.Where(r => r.Kind == "Succeeded").Sum(r => r.Total),
            rows.Where(r => r.Kind == "Failed").Sum(r => r.Total),
            Counts(rows, "Failed", "unclassified"),
            Counts(rows, "Stopped", AutomationStopCodes.Other));
    }

    /// <summary>The counts of one kind, the largest first.</summary>
    private static List<AutomationCountDto> Counts(List<Row> rows, string kind, string withoutCode) => rows
        .Where(r => r.Kind == kind)
        .Select(r => new AutomationCountDto(r.Code ?? withoutCode, r.Total))
        .OrderByDescending(c => c.Count).ThenBy(c => c.Code, StringComparer.Ordinal)
        .ToList();

    private sealed class Row
    {
        public string Kind { get; set; } = "";
        public string? Code { get; set; }
        public int Total { get; set; }
        public DateTimeOffset? OldestAt { get; set; }
    }
}
