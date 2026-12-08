namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>
/// The workspace audit rows of a rule's lifecycle. Each row is added to the same unit of work as the change it describes, so
/// it commits with it or not at all. A caller records only after the aggregate has actually changed: a refused command or a
/// no-op writes no row. The row carries the rule's name, status, version, runner and board before and after the change, and
/// the reason when the platform made it. It never carries the trigger, the conditions, the actions, a webhook address or a
/// secret. A change the platform made has no person behind it, so it is recorded with the system actor.
/// </summary>
public static class AutomationRuleAudit
{
    public const string RuleResourceKind = "automation.rule";

    public const string Created = "AutomationRuleCreated";
    public const string Edited = "AutomationRuleEdited";
    public const string RunnerChanged = "AutomationRuleRunnerChanged";
    public const string Enabled = "AutomationRuleEnabled";
    public const string Disabled = "AutomationRuleDisabled";
    public const string Removed = "AutomationRuleRemoved";
    public const string Restored = "AutomationRuleRestored";

    /// <summary>The actor of a change the platform made (an archived board, a failed runner check, a failure limit).</summary>
    public static readonly Guid SystemActor = Guid.Empty;

    public static AutomationRuleAuditState Capture(AutomationRule rule, string? reason = null) =>
        new(rule.Name, rule.Status.ToString(), rule.ConfigurationVersion, rule.ExecutorUserId, rule.BoardId, reason);

    /// <summary>
    /// Disables an Active rule the platform stopped (a failure limit, a lost runner, an archived board). The row is written
    /// only when the rule was Active: a rule already off is left alone and gets no row.
    /// </summary>
    public static async Task DisableByPlatformAsync(
        IAuditService? audit,
        AutomationRule rule,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var wasEnabled = rule.IsEnabled;
        var before = Capture(rule);
        rule.DisableAutomatically(reason, now);
        if (wasEnabled && audit is not null)
            await RecordAsync(audit, rule, SystemActor, Disabled, before, cancellationToken, reason);
    }

    public static Task RecordAsync(
        IAuditService audit,
        AutomationRule rule,
        Guid actorId,
        string action,
        AutomationRuleAuditState? before,
        CancellationToken cancellationToken,
        string? reason = null)
    {
        return audit.RecordAsync(
            rule.WorkspaceId,
            actorId,
            action,
            ResourceRef.Create(ResourceKind.Create(RuleResourceKind), rule.Id, rule.WorkspaceId),
            AuditMetadata.Create(),
            AuditSeverity.Info,
            cancellationToken: cancellationToken,
            change: new AuditChange(null, null, before, Capture(rule, reason)));
    }
}

/// <summary>A rule's audited facts at one moment. The reason is set only on a row for a change the platform made.</summary>
public sealed record AutomationRuleAuditState(
    string Name,
    string Status,
    int Version,
    Guid? RunnerUserId,
    Guid? BoardId,
    string? Reason = null);
