namespace Notrelix.Application.Features.Automation.Public.ConnectionUsage;

/// <summary>
/// One live Automation rule that references a provider connection (its action configuration carries the connection's
/// identity, never a secret). Runner is the person the rule runs as; QueuedRuns counts its executions not yet started.
/// </summary>
public sealed record AutomationRuleUsingConnection(
    Guid RuleId, string Name, Guid? BoardId, bool IsEnabled, Guid? RunnerUserId, int QueuedRuns);

/// <summary>
/// Automation-published fact for Integrations: which live rules of a Workspace reference a connection. Integrations
/// asks the question; it never reads Automation persistence. Archived (deleted) rules are not listed.
/// </summary>
public interface IAutomationConnectionUsage
{
    Task<IReadOnlyList<AutomationRuleUsingConnection>> ListRulesUsingAsync(
        Guid workspaceId, Guid connectionId, CancellationToken cancellationToken);
}
