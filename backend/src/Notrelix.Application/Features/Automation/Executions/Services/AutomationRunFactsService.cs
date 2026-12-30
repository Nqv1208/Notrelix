using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.Public.RunOutcomes;

namespace Notrelix.Application.Features.Automation.Executions.Services;

/// <summary>Automation-owned implementation of the run counts Analytics reports: two GROUP BY reads over the Workspace's executions, no row loaded.</summary>
public sealed class AutomationRunFactsService : IAutomationRunFacts
{
    private readonly IAutomationDbContext _context;

    public AutomationRunFactsService(IAutomationDbContext context) => _context = context;

    public async Task<AutomationRunOutcomeFact> OutcomesAsync(
        Guid workspaceId, DateTimeOffset since, Guid? ruleId, CancellationToken cancellationToken)
    {
        var finished = _context.AutomationExecutions.AsNoTracking()
            .Where(e => e.WorkspaceId == workspaceId && e.StartedAt >= since
                && (e.Status == AutomationExecutionStatus.Succeeded || e.Status == AutomationExecutionStatus.Failed
                    || e.Status == AutomationExecutionStatus.Cancelled));
        if (ruleId is { } rule) finished = finished.Where(e => e.RuleId == rule);

        var byOutcome = await finished
            .GroupBy(e => new { e.Status, e.FailureClass })
            .Select(g => new { g.Key.Status, g.Key.FailureClass, Runs = g.Count() })
            .ToListAsync(cancellationToken);

        return new AutomationRunOutcomeFact(
            byOutcome.Where(r => r.Status == AutomationExecutionStatus.Succeeded).Sum(r => r.Runs),
            byOutcome.Where(r => r.Status == AutomationExecutionStatus.Failed).Sum(r => r.Runs),
            byOutcome.Where(r => r.Status == AutomationExecutionStatus.Cancelled).Sum(r => r.Runs),
            byOutcome.Where(r => r.Status == AutomationExecutionStatus.Failed)
                .GroupBy(r => r.FailureClass?.ToString() ?? "Unclassified")
                .Select(g => new AutomationFailureCategoryFact(g.Key, g.Sum(r => r.Runs)))
                .OrderByDescending(c => c.Runs).ThenBy(c => c.Category, StringComparer.Ordinal)
                .ToList());
    }
}
