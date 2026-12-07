using System.Text.Json;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Automation.Public.ConnectionUsage;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;

namespace Notrelix.Infrastructure.CrossContext.Integrations.Automation;

/// <summary>
/// Automation-owned answer to Integrations' "which rules use this connection". A rule references a connection by the
/// connection's identity in one of its action configurations (<c>connectionId</c>, AUT-029: never a secret). Only live
/// rules of the workspace are read, bounded by the per-workspace rule ceiling, so the scan stays small.
/// </summary>
public sealed class AutomationConnectionUsageAdapter : IAutomationConnectionUsage
{
    internal const string ConnectionIdProperty = "connectionId";

    private readonly IAutomationDbContext _context;

    public AutomationConnectionUsageAdapter(IAutomationDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<AutomationRuleUsingConnection>> ListRulesUsingAsync(
        Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
    {
        var rules = await _context.AutomationRules.AsNoTracking()
            .Where(r => r.WorkspaceId == workspaceId && r.Status != AutomationRuleStatus.Archived)
            .OrderBy(r => r.Name)
            .Take(AutomationRuleLimits.MaxRulesPerWorkspace)
            .ToListAsync(cancellationToken);

        var referencing = rules.Where(r => ReferencesConnection(r, connectionId)).ToList();
        if (referencing.Count == 0) return [];

        var ids = referencing.Select(r => r.Id).ToList();
        var queued = await _context.AutomationExecutions.AsNoTracking()
            .Where(e => e.WorkspaceId == workspaceId
                && e.Status == AutomationExecutionStatus.Queued
                && ids.Contains(e.RuleId))
            .GroupBy(e => e.RuleId)
            .Select(g => new { RuleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RuleId, x => x.Count, cancellationToken);

        return referencing.Select(r => new AutomationRuleUsingConnection(
            r.Id,
            r.Name,
            r.BoardId,
            r.IsEnabled,
            r.ExecutorUserId,
            queued.GetValueOrDefault(r.Id))).ToList();
    }

    internal static bool ReferencesConnection(AutomationRule rule, Guid connectionId)
    {
        var target = connectionId.ToString();
        foreach (var action in rule.Configuration.Actions)
        {
            if (string.IsNullOrWhiteSpace(action.Configuration)) continue;
            try
            {
                using var document = JsonDocument.Parse(action.Configuration);
                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty(ConnectionIdProperty, out var value)
                    && value.ValueKind == JsonValueKind.String
                    && string.Equals(value.GetString(), target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            catch (JsonException)
            {
                // A configuration that is not JSON references nothing; its own validator reports it.
            }
        }
        return false;
    }
}
