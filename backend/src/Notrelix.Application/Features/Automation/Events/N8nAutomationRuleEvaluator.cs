using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Application.Features.Workspaces.Public.Teams;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Events.Automation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Features.Automation.Ports;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.Application.Features.Automation.Events;

/// <summary>
/// Evaluates the runtime-reachable Work automation triggers ("ItemAssigned",
/// "ItemMovedToGroup", "ItemCreated") and, for each matching active rule with
/// a dispatchable action, creates an <see cref="AutomationExecution"/> and
/// stages a durable outbox intent. The intent routes explicitly by action
/// type: "MoveItem" rules stage the Work target-action dispatch (executed
/// through the Automation→Work port); "Webhook" and single-action "SlackMessage"
/// rules stage the n8n dispatch (the Slack message goes through the Integrations operation); any other configured action type fails the execution closed —
/// it is never silently rerouted to the wrong dispatcher (debt:
/// M8-AUTOMATION-ACTION-PARITY). Both dispatch intents commit atomically
/// with the consumer's transaction; the HTTP or target-action dispatch is
/// performed by a MassTransit consumer after commit. No process-local queue.
/// </summary>
public sealed class N8nAutomationRuleEvaluator
{
    private readonly IAutomationDbContext _context;
    private readonly IIntegrationEventCollector _events;
    private readonly IDateTimeProvider _clock;
    private readonly AutomationGuardOptions _guards;
    private readonly ILogger<N8nAutomationRuleEvaluator> _logger;
    private readonly IWorkActionPort? _workActions;
    private readonly IAccountStatusFacts? _accountStatus;
    private readonly IAutomationMessagePort? _messages;
    private readonly AutomationRuleStanding? _standing;
    private readonly IAuditService? _audit;

    private const string NoExecutorReason = "The rule has no executor and cannot run; recreate it.";

    /// <summary>The reason of the circuit breaker, for this number of failures.</summary>
    internal static string RepeatedFailuresReason(string failures) => $"Disabled after {failures} consecutive failed executions.";

    /// <summary>UC-AUT-B05: the most items one board occurrence runs. Items beyond it are not run and one skipped record says so.</summary>
    public const int MaxItemsPerScheduledOccurrence = 500;

    /// <summary>
    /// UC-AUT-B05: the most items one board occurrence reads and checks against the conditions, matching or not. A board
    /// with few matches stops here; the same skipped record says the occurrence was capped.
    /// </summary>
    public const int MaxItemsScannedPerScheduledOccurrence = 2000;

    /// <summary>How many item ids one read of a board's items returns.</summary>
    private const int ItemPageSize = 500;

    public N8nAutomationRuleEvaluator(
        IAutomationDbContext context,
        IIntegrationEventCollector events,
        IDateTimeProvider clock,
        IOptions<AutomationGuardOptions>? guards = null,
        ILogger<N8nAutomationRuleEvaluator>? logger = null,
        IWorkActionPort? workActions = null,
        IAccountStatusFacts? accountStatus = null,
        IAutomationMessagePort? messages = null,
        AutomationRuleStanding? standing = null,
        IAuditService? audit = null,
        ITeamMembershipFacts? teams = null)
    {
        _teams = teams;
        _audit = audit;
        _standing = standing;
        _messages = messages;
        _accountStatus = accountStatus;
        _workActions = workActions;
        _context = context;
        _events = events;
        _clock = clock;
        _guards = guards?.Value ?? new AutomationGuardOptions();
        _logger = logger ?? NullLogger<N8nAutomationRuleEvaluator>.Instance;
    }

    private readonly ITeamMembershipFacts? _teams;

    // One evaluator instance can evaluate rules of several accounts and workspaces (a sweeper), so each answer is kept per id.
    private readonly Dictionary<Guid, bool> _accountOperating = [];

    private async Task<bool> AccountIsOperatingAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // Read once per account per evaluator. Without the port (a host that does not register Accounts) nothing is blocked.
        if (_accountStatus is null) return true;
        if (!_accountOperating.TryGetValue(accountId, out var operating))
        {
            operating = (await _accountStatus.GetAsync(accountId, cancellationToken)).IsOperating();
            _accountOperating[accountId] = operating;
        }

        return operating;
    }

    private readonly Dictionary<Guid, bool> _workspacePaused = [];

    /// <summary>UC-AUT-N06: the workspace's pause-all switch, read once per workspace per evaluator. A workspace never paused has no row.</summary>
    private async Task<bool> WorkspaceIsPausedAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        if (!_workspacePaused.TryGetValue(workspaceId, out var paused))
        {
            paused = await _context.WorkspaceAutomationSwitches
                .AsNoTracking()
                .AnyAsync(s => s.WorkspaceId == workspaceId && s.IsPaused, cancellationToken);
            _workspacePaused[workspaceId] = paused;
        }

        return paused;
    }

    public Task ExecuteAsync(
        AutomationTriggerContext trigger,
        CancellationToken cancellationToken) =>
        EvaluateAsync(trigger, onlyRuleId: null, cancellationToken);

    /// <summary>
    /// UC-AUT-B06: a person pressed Run on an item for a manual rule. Only that rule is evaluated, with the item as the
    /// triggering item and the person as the trigger actor, through the same checks an event-triggered run gets
    /// (runner permission, conditions, account state, rate limit). Each press is its own trigger, so the caller's
    /// idempotency key is what makes a repeated request one execution. Returns the execution the press created, or
    /// null when nothing was kept (the rule is not active, or the press was rate limited and already told).
    /// </summary>
    public async Task<AutomationExecution?> ExecuteManualAsync(
        Guid ruleId,
        Guid accountId,
        Guid workspaceId,
        Guid boardId,
        Guid itemId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var triggerId = Guid.CreateVersion7();
        await EvaluateAsync(
            new AutomationTriggerContext(
                accountId, workspaceId, "Manual", triggerId, actorUserId, triggerId, null, _clock.UtcNow, boardId, itemId),
            ruleId,
            cancellationToken);
        return _context.AutomationExecutions.Local.FirstOrDefault(e => e.RuleId == ruleId && e.TriggerId == triggerId);
    }

    /// <summary>
    /// UC-AUT-B05: one occurrence of a scheduled rule. Only that rule is evaluated, on the occurrence's stable
    /// <paramref name="occurrenceId"/> as its trigger id, so the same rule-and-trigger unique index that stops a
    /// redelivered fact also stops a second scheduler instance from starting the same occurrence twice.
    /// </summary>
    public Task ExecuteScheduledAsync(
        Guid ruleId,
        Guid accountId,
        Guid workspaceId,
        Guid occurrenceId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken) =>
        EvaluateAsync(
            new AutomationTriggerContext(
                accountId, workspaceId, "ScheduleTrigger", occurrenceId, null, occurrenceId, null, occurredAt,
                ScheduledOccurrenceId: occurrenceId),
            ruleId,
            cancellationToken);

    /// <summary>
    /// UC-AUT-B05: one occurrence of a board-scoped scheduled rule. The occurrence acts on each live item of the rule's
    /// board that matches the rule's conditions at fire time, one execution per (rule, occurrence, item): the trigger id is
    /// derived from those three, so a retry, a restart or a second worker never duplicates an item. Items beyond
    /// <see cref="MaxItemsPerScheduledOccurrence"/> are not run, and one skipped record says so for the occurrence.
    /// Item reads go through the Work Management port; the per-item start is the same evaluation an event-triggered rule gets.
    /// </summary>
    public async Task ExecuteScheduledBoardAsync(
        Guid ruleId,
        Guid accountId,
        Guid workspaceId,
        Guid occurrenceId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var rule = await _context.AutomationRules.FirstOrDefaultAsync(r =>
            r.Id == ruleId && r.AccountId == accountId && r.WorkspaceId == workspaceId
            && r.Status == AutomationRuleStatus.Active, cancellationToken);
        if (rule is null || rule.BoardId is not { } boardId || !rule.HasExecutor || _workActions is null) return;

        // UC-AUT-N06: a paused workspace runs nothing, and one record says so for the occurrence instead of one per item.
        if (await WorkspaceIsPausedAsync(workspaceId, cancellationToken))
        {
            var pausedTriggerId = ScheduledPausedTriggerId(occurrenceId);
            if (!await _context.AutomationExecutions.AsNoTracking()
                    .AnyAsync(e => e.RuleId == rule.Id && e.TriggerId == pausedTriggerId, cancellationToken))
            {
                _context.AutomationExecutions.Add(AutomationExecution.CreateSkipped(
                    accountId, workspaceId, rule.Id, pausedTriggerId, occurredAt, rule.ConfigurationVersion,
                    AutomationRuleSnapshot.From(rule).Serialize(), _clock.UtcNow, AutomationSkipReasons.WorkspacePaused));
            }

            return;
        }

        var principal = new AutomationPrincipal(accountId, rule.ExecutorUserId!.Value, workspaceId);
        var toRun = new List<Guid>();
        var scanned = 0;
        var capped = false;
        Guid? after = null;
        while (!capped)
        {
            var batch = await _workActions.ListActiveItemIdsAsync(boardId, after, ItemPageSize, principal, cancellationToken);
            foreach (var itemId in batch)
            {
                // Scan cap: an item beyond the scan limit is never read, whether or not it would match.
                if (scanned == MaxItemsScannedPerScheduledOccurrence)
                {
                    capped = true;
                    break;
                }

                scanned++;
                if (rule.Configuration.Condition is not null)
                {
                    // Items whose conditions do not hold, or cannot be read, are not counted and leave no record: the
                    // occurrence acts on matching items only. An unreadable item is not run either.
                    var itemTrigger = ScheduledItemTrigger(accountId, workspaceId, occurrenceId, occurredAt, boardId, itemId);
                    if (await ConditionsOutcomeAsync(rule, itemTrigger, cancellationToken) != ConditionOutcome.Holds) continue;
                }

                if (toRun.Count == MaxItemsPerScheduledOccurrence)
                {
                    capped = true;
                    break;
                }

                toRun.Add(itemId);
            }

            if (batch.Count < ItemPageSize) break;
            after = batch[^1];
        }

        foreach (var itemId in toRun)
        {
            await EvaluateAsync(
                ScheduledItemTrigger(accountId, workspaceId, occurrenceId, occurredAt, boardId, itemId),
                ruleId,
                cancellationToken);
        }

        if (capped)
        {
            var capTriggerId = ScheduledCapTriggerId(occurrenceId);
            var recorded = await _context.AutomationExecutions.AsNoTracking()
                .AnyAsync(e => e.RuleId == rule.Id && e.TriggerId == capTriggerId, cancellationToken);
            if (!recorded)
            {
                _context.AutomationExecutions.Add(AutomationExecution.CreateSkipped(
                    accountId,
                    workspaceId,
                    rule.Id,
                    capTriggerId,
                    occurredAt,
                    rule.ConfigurationVersion,
                    AutomationRuleSnapshot.From(rule).Serialize(),
                    _clock.UtcNow,
                    AutomationSkipReasons.ItemCapReached));
            }
        }
    }

    private static AutomationTriggerContext ScheduledItemTrigger(
        Guid accountId, Guid workspaceId, Guid occurrenceId, DateTimeOffset occurredAt, Guid boardId, Guid itemId) =>
        new(accountId, workspaceId, "ScheduleTrigger", ScheduledItemTriggerId(occurrenceId, itemId), null,
            occurrenceId, null, occurredAt, boardId, itemId, ScheduledOccurrenceId: occurrenceId);

    /// <summary>The stable trigger id of one item in one occurrence: a retry of the occurrence finds the same id.</summary>
    public static Guid ScheduledItemTriggerId(Guid occurrenceId, Guid itemId) =>
        new(System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes($"scheduled-occurrence-item:{occurrenceId:N}:{itemId:N}")));

    /// <summary>The stable trigger id of the one paused record of a board occurrence.</summary>
    public static Guid ScheduledPausedTriggerId(Guid occurrenceId) =>
        new(System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes($"scheduled-occurrence-paused:{occurrenceId:N}")));

    /// <summary>The stable trigger id of the one item-cap record of an occurrence.</summary>
    public static Guid ScheduledCapTriggerId(Guid occurrenceId) =>
        new(System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes($"scheduled-occurrence-cap:{occurrenceId:N}")));

    private async Task EvaluateAsync(
        AutomationTriggerContext trigger,
        Guid? onlyRuleId,
        CancellationToken cancellationToken)
    {
        // The integration event carries authoritative account/workspace scope;
        // no resource re-resolution is required at this stage.
        var workspaceId = trigger.WorkspaceId;
        var accountId = trigger.AccountId;

        var rules = await _context.AutomationRules
            .Where(rule =>
                rule.WorkspaceId == workspaceId &&
                rule.AccountId == accountId &&
                rule.Status == AutomationRuleStatus.Active &&
                (onlyRuleId == null || rule.Id == onlyRuleId))
            .ToListAsync(cancellationToken);

        // AUT-022: when the fact was caused by an Automation execution, resolve
        // that execution's ancestry (rule ids + depth). A fact without causation
        // information, or one whose causation is not an execution of this
        // workspace, is not Automation-caused and behaves as before.
        var ancestry = await ResolveAncestryAsync(trigger, cancellationToken);

        foreach (var rule in rules)
        {
            if (rule.Configuration.Trigger.Type != trigger.TriggerType)
            {
                continue;
            }

            // AU-2: a board-scoped rule triggers only for facts of its board, and only when
            // the fact passes the rule's trigger filter (the group the item moved to).
            if (rule.BoardId is { } ruleBoardId && trigger.BoardId != ruleBoardId)
            {
                continue;
            }

            if (!PassesTriggerFilter(rule, trigger))
            {
                continue;
            }

            // AUT-020: a rule with no bound executor (it predates the binding and
            // had no creator on record) can never run. Fail closed and stop it at
            // its first evaluation, visibly, instead of running as someone else.
            if (!rule.HasExecutor)
            {
                await AutomationRuleAudit.DisableByPlatformAsync(_audit, rule, NoExecutorReason, _clock.UtcNow, cancellationToken);
                _logger.LogWarning(
                    "Automation rule {RuleId} was disabled: it has no executor.", rule.Id);
                continue;
            }

            var exists = await _context.AutomationExecutions
                .AsNoTracking()
                .AnyAsync(execution =>
                    execution.RuleId == rule.Id &&
                    execution.TriggerId == trigger.SourceEventId,
                    cancellationToken);

            if (exists) continue;

            // UC-AUT-N06: a paused workspace starts nothing. The fact is kept as a Skipped execution with the reason, once per
            // fact (the check above); the rule itself is not touched, so a resume lets the next fact run it.
            if (await WorkspaceIsPausedAsync(workspaceId, cancellationToken))
            {
                AddSkipped(rule, trigger, AutomationSkipReasons.WorkspacePaused);
                continue;
            }

            // Fire-time check (AUT-020, UC-AUT-B05): a runner who lost the permission the rule's actions need does not
            // get an execution; the rule is switched off on the rule itself, with the reason a person sees.
            if (_standing is not null
                && await _standing.FindRunnerPermissionStopAsync(rule, cancellationToken) is { } lostPermission)
            {
                await AutomationRuleAudit.DisableByPlatformAsync(_audit, rule, lostPermission, _clock.UtcNow, cancellationToken);
                _logger.LogWarning("Automation rule {RuleId} was disabled: {Reason}", rule.Id, lostPermission);
                continue;
            }

            // A suspended or closed Account is read-only (UC-WSP-D06): the rule does not run and nothing is
            // dispatched; the fact is kept as a Skipped execution with the reason, once per fact (the check above).
            if (!await AccountIsOperatingAsync(accountId, cancellationToken))
            {
                _context.AutomationExecutions.Add(AutomationExecution.CreateSkipped(
                    accountId,
                    workspaceId,
                    rule.Id,
                    trigger.SourceEventId,
                    trigger.OccurredAt,
                    rule.ConfigurationVersion,
                    AutomationRuleSnapshot.From(rule).Serialize(),
                    _clock.UtcNow,
                    AccountStatusReasons.Suspended));
                continue;
            }

            // AU-5: the rule's conditions (all must hold) are read from the triggering item now.
            // UC-AUT-C02: conditions that were evaluated and not met are kept as a Skipped execution;
            // a condition that cannot be evaluated at all still fails closed without a record.
            if (rule.Configuration.Condition is not null)
            {
                var outcome = await ConditionsOutcomeAsync(rule, trigger, cancellationToken);
                if (outcome == ConditionOutcome.Unevaluable)
                {
                    // Not Failed: an item that is gone or closed to the runner is not the rule's defect, and a Failed
                    // run would count toward switching the rule off. It is kept visible with its own reason instead.
                    AddSkipped(rule, trigger, AutomationSkipReasons.ConditionsUnevaluable);
                    continue;
                }

                if (outcome == ConditionOutcome.NotMet)
                {
                    AddSkipped(rule, trigger, null);
                    continue;
                }
            }

            if (ancestry is not null && IsSuppressedByAncestry(rule, ancestry))
            {
                // UC-AUT-G03: the stop is told in the run history, once per fact (the check above).
                AddSkipped(rule, trigger, AutomationSkipReasons.ChainStopped);
                continue;
            }

            var stop = await IsThrottledOrTrippedAsync(rule, trigger, cancellationToken);
            if (stop != RunawayStop.None)
            {
                // A rule switched off after repeated failures says so on the rule itself; a rate limit is told once
                // per window, so a runaway rule cannot fill its own history.
                if (stop == RunawayStop.RateLimited
                    && !_context.AutomationExecutions.Local.Any(e =>
                        e.RuleId == rule.Id && e.Status == AutomationExecutionStatus.Skipped
                        && e.Error == AutomationSkipReasons.RateLimited)
                    && !await _context.AutomationExecutions.AsNoTracking().AnyAsync(e =>
                        e.RuleId == rule.Id && e.Status == AutomationExecutionStatus.Skipped
                        && e.Error == AutomationSkipReasons.RateLimited
                        && e.CreatedAt > trigger.OccurredAt - TimeSpan.FromSeconds(_guards.RateWindowSeconds),
                        cancellationToken))
                {
                    AddSkipped(rule, trigger, AutomationSkipReasons.RateLimited);
                }

                continue;
            }

            var execution = AutomationExecution.Create(
                accountId,
                workspaceId,
                rule.Id,
                trigger.SourceEventId,
                trigger.OccurredAt,
                ancestry?.ParentExecutionId,
                ancestry is null ? 0 : ancestry.ParentDepth + 1,
                // AU-4: the execution finishes on the version it started with.
                rule.ConfigurationVersion,
                AutomationRuleSnapshot.From(rule).Serialize(),
                // I03: kept so a manual rerun acts on the same item as the fact's actor.
                rule.BoardId is null ? null : trigger.ItemId,
                trigger.ActorUserId,
                scheduledOccurrenceId: trigger.ScheduledOccurrenceId);

            _context.AutomationExecutions.Add(execution);

            if (rule.Configuration.Action.Type == AutomationActionConfigs.Types.Webhook
                || (rule.Configuration.Action.Type == AutomationActionConfigs.Types.SlackMessage && rule.Configuration.Actions.Count == 1))
            {
                _events.Add(new N8nDispatchRequestedV1(
                    Guid.CreateVersion7(),
                    execution.Id,
                    rule.Id,
                    accountId,
                    workspaceId,
                    _clock.UtcNow,
                    trigger.CorrelationId,
                    trigger.SourceEventId,
                    trigger.CausationId));
            }
            else if (rule.Configuration.Actions.All(action => AutomationActionConfigs.ActsOnItem(action.Type)))
            {
                _events.Add(new AutomationMoveItemRequestedV1(
                    Guid.CreateVersion7(),
                    execution.Id,
                    rule.Id,
                    accountId,
                    workspaceId,
                    trigger.ActorUserId,
                    _clock.UtcNow,
                    trigger.CorrelationId,
                    trigger.CausationId,
                    // AU-1: a board-scoped rule acts on the item the fact was about.
                    rule.BoardId is null ? null : trigger.ItemId));
            }
            else
            {
                // Fail closed: an action type without a runtime executor is never silently
                // rerouted to another dispatcher; the execution ends visibly instead.
                var failedAt = _clock.UtcNow;
                execution.Start(failedAt);
                execution.Fail(
                    AutomationFailureClass.InvalidConfiguration,
                    $"Action type '{rule.Configuration.Action.Type}' has no runtime executor.",
                    failedAt);
            }
        }
    }

    /// <summary>Why a rule that matched a fact was stopped by its guards.</summary>
    private enum RunawayStop
    {
        None,
        Disabled,
        RateLimited,
    }

    /// <summary>Keeps the fact as a Skipped execution on the rule's version: nothing runs and no failure counts.</summary>
    private void AddSkipped(AutomationRule rule, AutomationTriggerContext trigger, string? reason) =>
        _context.AutomationExecutions.Add(AutomationExecution.CreateSkipped(
            trigger.AccountId,
            trigger.WorkspaceId,
            rule.Id,
            trigger.SourceEventId,
            trigger.OccurredAt,
            rule.ConfigurationVersion,
            AutomationRuleSnapshot.From(rule).Serialize(),
            _clock.UtcNow,
            reason));

    /// <summary>The three answers of a condition check: held, evaluated and not met, or not evaluable at all.</summary>
    private enum ConditionOutcome
    {
        Holds,
        NotMet,
        Unevaluable,
    }

    private async Task<ConditionOutcome> ConditionsOutcomeAsync(
        AutomationRule rule, AutomationTriggerContext trigger, CancellationToken cancellationToken)
    {
        // Fail closed: conditions read the triggering item of the rule's own board, as the rule's
        // executor; anything missing means the conditions cannot be evaluated.
        if (_workActions is null
            || rule.BoardId is not { } boardId
            || trigger.ItemId is not { } itemId
            || rule.ExecutorUserId is not { } executor
            || !AutomationConditions.TryParse(rule.Configuration.Condition!.RawJson, out var conditions))
        {
            return ConditionOutcome.Unevaluable;
        }

        try
        {
            var facts = await _workActions.GetItemFactsAsync(
                itemId, boardId, new AutomationPrincipal(trigger.AccountId, executor, trigger.WorkspaceId), cancellationToken);
            return await AutomationConditions.HoldsAsync(
                conditions, facts, trigger.ActorUserId, _clock.UtcNow, trigger.WorkspaceId, _teams, cancellationToken)
                ? ConditionOutcome.Holds
                : ConditionOutcome.NotMet;
        }
        catch (Exception ex) when (ex is NotFoundException or ForbiddenException)
        {
            return ConditionOutcome.Unevaluable;
        }
    }

    /// <summary>
    /// AU-2: the trigger's runtime filter. <c>{"groupId":"…"}</c> matches when the item moved
    /// into that group; a trigger without a filter matches every fact of its type.
    /// </summary>
    private static bool PassesTriggerFilter(AutomationRule rule, AutomationTriggerContext trigger)
    {
        var configuration = rule.Configuration.Trigger.Configuration;
        // UC-AUT-B08: fails closed; only the chosen event of the chosen repository matches.
        if (trigger.TriggerType == ProviderEventTrigger.Type)
            return ProviderEventTrigger.TryParse(configuration, out var repositoryId, out var eventKind)
                && repositoryId == trigger.RepositoryId && eventKind == trigger.ProviderEvent;
        if (string.IsNullOrWhiteSpace(configuration)) return true;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(configuration);
            var root = document.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object) return true;

            return Matches(root, "groupId", trigger.GroupId)
                && Matches(root, "fromGroupId", trigger.FromGroupId);
        }
        catch (System.Text.Json.JsonException)
        {
            return true;
        }

        static bool Matches(System.Text.Json.JsonElement root, string name, Guid? actual) =>
            !root.TryGetProperty(name, out var wanted)
            || wanted.ValueKind != System.Text.Json.JsonValueKind.String
            || !Guid.TryParse(wanted.GetString(), out var wantedId)
            || actual == wantedId;
    }

    /// <summary>The chain of Automation executions that caused the trigger fact.</summary>
    private sealed record ExecutionAncestry(
        Guid ParentExecutionId,
        int ParentDepth,
        IReadOnlySet<Guid> RuleIds);

    private async Task<ExecutionAncestry?> ResolveAncestryAsync(
        AutomationTriggerContext trigger,
        CancellationToken cancellationToken)
    {
        if (trigger.CausationId is not { } causationId)
        {
            return null;
        }

        var parent = await _context.AutomationExecutions
            .AsNoTracking()
            .Where(e => e.Id == causationId && e.WorkspaceId == trigger.WorkspaceId)
            .Select(e => new { e.Id, e.RuleId, e.ChainDepth, e.CausationExecutionId })
            .FirstOrDefaultAsync(cancellationToken);

        if (parent is null)
        {
            return null;
        }

        // Walk the causation chain (bounded by the depth cap) so a rule that
        // already appears anywhere upstream is recognised, not only the
        // immediate parent: A -> B -> A is a loop even though B != A.
        var ruleIds = new HashSet<Guid> { parent.RuleId };
        var next = parent.CausationExecutionId;
        for (var hop = 0; next is { } id && hop < _guards.MaxChainDepth; hop++)
        {
            var ancestor = await _context.AutomationExecutions
                .AsNoTracking()
                .Where(e => e.Id == id && e.WorkspaceId == trigger.WorkspaceId)
                .Select(e => new { e.RuleId, e.CausationExecutionId })
                .FirstOrDefaultAsync(cancellationToken);
            if (ancestor is null)
            {
                break;
            }

            ruleIds.Add(ancestor.RuleId);
            next = ancestor.CausationExecutionId;
        }

        return new ExecutionAncestry(parent.Id, parent.ChainDepth, ruleIds);
    }

    private bool IsSuppressedByAncestry(AutomationRule rule, ExecutionAncestry ancestry)
    {
        if (ancestry.RuleIds.Contains(rule.Id))
        {
            _logger.LogWarning(
                "Automation rule {RuleId} was not triggered by a fact its own chain caused (execution {ParentExecutionId}).",
                rule.Id, ancestry.ParentExecutionId);
            return true;
        }

        if (ancestry.ParentDepth + 1 > _guards.MaxChainDepth)
        {
            _logger.LogWarning(
                "Automation rule {RuleId} was not triggered: the chain from execution {ParentExecutionId} reached depth {MaxChainDepth}.",
                rule.Id, ancestry.ParentExecutionId, _guards.MaxChainDepth);
            return true;
        }

        return false;
    }

    /// <summary>
    /// UC-AUT-E05: tells the person the rule runs as that it stopped, once per stop (the operation id is
    /// the rule and its new version, so a redelivered fact never notifies twice). The notice names the item whose
    /// fact tripped the rule, because a notification belongs to an item the person can see.
    /// </summary>
    private async Task NotifyRunnerAsync(AutomationRule rule, AutomationTriggerContext trigger, string reason, CancellationToken cancellationToken)
    {
        if (_messages is null || rule.ExecutorUserId is not { } runner || runner == Guid.Empty) return;
        var operationId = new Guid(System.Security.Cryptography.MD5.HashData(
            System.Text.Encoding.UTF8.GetBytes($"auto-disable:{rule.Id:N}:{rule.Version}")));
        await _messages.NotifyMemberAsync(
            rule.AccountId, rule.WorkspaceId, runner, trigger.ItemId, null, operationId,
            $"The rule \"{rule.Name}\" was turned off", reason, cancellationToken);
    }

    /// <summary>
    /// Per-rule runaway protection: true when the rule must not start another
    /// execution for this fact. A rule whose most recent finished executions
    /// (since it was last enabled or edited) all failed is disabled; a rule
    /// that already started its allowance of executions in the window is
    /// throttled for this fact.
    /// </summary>
    private async Task<RunawayStop> IsThrottledOrTrippedAsync(
        AutomationRule rule,
        AutomationTriggerContext trigger,
        CancellationToken cancellationToken)
    {
        var since = rule.UpdatedAt ?? rule.CreatedAt;
        var recent = await _context.AutomationExecutions
            .AsNoTracking()
            .Where(e => e.RuleId == rule.Id
                && e.CreatedAt > since
                && (e.Status == AutomationExecutionStatus.Succeeded
                    || e.Status == AutomationExecutionStatus.Failed
                    || e.Status == AutomationExecutionStatus.Cancelled))
            .OrderByDescending(e => e.CreatedAt)
            .Take(_guards.ConsecutiveFailureLimit)
            .Select(e => e.Status)
            .ToListAsync(cancellationToken);

        if (recent.Count >= _guards.ConsecutiveFailureLimit
            && recent.All(status => status == AutomationExecutionStatus.Failed))
        {
            var reason = RepeatedFailuresReason($"{_guards.ConsecutiveFailureLimit}");
            await AutomationRuleAudit.DisableByPlatformAsync(_audit, rule, reason, _clock.UtcNow, cancellationToken);
            await NotifyRunnerAsync(rule, trigger, reason, cancellationToken);
            _logger.LogWarning(
                "Automation rule {RuleId} was disabled after {Failures} consecutive failed executions.",
                rule.Id, _guards.ConsecutiveFailureLimit);
            return RunawayStop.Disabled;
        }

        // Each event-triggered execution counts on its own. The executions one scheduled occurrence fans out to share
        // its occurrence id and count as one start, so a fan-out cannot exceed the limit and a second occurrence in the
        // window still counts. The trigger's own occurrence is left out, so its later items and a retry are not
        // throttled by their own siblings.
        var windowStart = trigger.OccurredAt - TimeSpan.FromSeconds(_guards.RateWindowSeconds);
        var inWindow = _context.AutomationExecutions
            .AsNoTracking()
            .Where(e => e.RuleId == rule.Id && e.CreatedAt > windowStart
                && e.Status != AutomationExecutionStatus.Skipped);
        var individual = await inWindow.CountAsync(e => e.ScheduledOccurrenceId == null, cancellationToken);
        var occurrences = await inWindow
            .Where(e => e.ScheduledOccurrenceId != null && e.ScheduledOccurrenceId != trigger.ScheduledOccurrenceId)
            .Select(e => e.ScheduledOccurrenceId)
            .Distinct()
            .CountAsync(cancellationToken);
        var started = individual + occurrences;

        if (started >= _guards.MaxExecutionsPerWindow)
        {
            _logger.LogWarning(
                "Automation rule {RuleId} was throttled: {Started} executions within {WindowSeconds}s.",
                rule.Id, started, _guards.RateWindowSeconds);
            return RunawayStop.RateLimited;
        }

        return RunawayStop.None;
    }

    public Task ExecuteAsync(
        BoardItemMemberAssignedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken)
    {
        return ExecuteAsync(new AutomationTriggerContext(
            integrationEvent.AccountIdValue,
            integrationEvent.WorkspaceIdValue,
            "ItemAssigned",
            integrationEvent.SourceEventId ?? integrationEvent.EventId,
            integrationEvent.AssignedBy,
            integrationEvent.CorrelationId,
            integrationEvent.CausationId,
            integrationEvent.OccurredAt,
            integrationEvent.BoardId,
            integrationEvent.ItemId), cancellationToken);
    }

    public Task ExecuteAsync(
        BoardItemMovedIntegrationEventV2 integrationEvent,
        CancellationToken cancellationToken)
    {
        var workspaceId = integrationEvent.WorkspaceId
            ?? throw new InvalidOperationException(
                "The moved-item fact carried no workspace scope; the tenant envelope is authoritative.");

        return ExecuteAsync(new AutomationTriggerContext(
            integrationEvent.AccountId
                ?? throw new InvalidOperationException(
                    "The moved-item fact carried no account scope; the tenant envelope is authoritative."),
            workspaceId,
            "ItemMovedToGroup",
            integrationEvent.EventId,
            integrationEvent.ActorUserId,
            integrationEvent.CorrelationId,
            integrationEvent.CausationId,
            integrationEvent.OccurredAt,
            integrationEvent.BoardId,
            integrationEvent.ItemId,
            integrationEvent.NewGroupId,
            integrationEvent.OldGroupId), cancellationToken);
    }

    public Task ExecuteAsync(
        BoardItemCreatedIntegrationEventV2 integrationEvent,
        CancellationToken cancellationToken)
    {
        var workspaceId = integrationEvent.WorkspaceId
            ?? throw new InvalidOperationException(
                "The created-item fact carried no workspace scope; the tenant envelope is authoritative.");

        return ExecuteAsync(new AutomationTriggerContext(
            integrationEvent.AccountId
                ?? throw new InvalidOperationException(
                    "The created-item fact carried no account scope; the tenant envelope is authoritative."),
            workspaceId,
            "ItemCreated",
            integrationEvent.EventId,
            integrationEvent.ActorUserId,
            integrationEvent.CorrelationId,
            integrationEvent.CausationId,
            integrationEvent.OccurredAt,
            integrationEvent.BoardId,
            integrationEvent.ItemId), cancellationToken);
    }
}
