using Notrelix.Application.Features.Workspaces.Public.Teams;
using Notrelix.Application.Features.Automation.Ports;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.RulesEngine;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>
/// AUT-020: proves that the user a rule runs as holds the action's permission on
/// the action's target before the rule is created or made executable. The
/// target context owns the decision (the canonical MoveItem policy); this
/// service only supplies the executor and the configured target through the
/// Automation→Work port. Webhook rules are governed by ManageIntegrations at the
/// pipeline and have no Work target here.
/// </summary>
public sealed class AutomationExecutorAuthority
{
    private readonly IWorkActionPort _workActions;
    private readonly IAutomationSlackConnectionCheck? _slackConnections;

    private readonly ITeamMembershipFacts? _teams;

    public AutomationExecutorAuthority(
        IWorkActionPort workActions, IAutomationSlackConnectionCheck? slackConnections = null, ITeamMembershipFacts? teams = null)
    {
        _teams = teams;
        _workActions = workActions;
        _slackConnections = slackConnections;
    }

    public async Task EnsureCanExecuteAsync(
        Guid accountId,
        Guid workspaceId,
        Guid executorUserId,
        AutomationActionDefinition action,
        CancellationToken cancellationToken,
        Guid? boardId = null)
    {
        var principal = new AutomationPrincipal(accountId, executorUserId, workspaceId);
        var isMoveItem = string.Equals(
            action.Type, AutomationMoveItemConfiguration.ActionType, StringComparison.OrdinalIgnoreCase);

        // AU-2: a board-scoped rule's board must be in the workspace and editable by its
        // executor whatever the action is; nothing about the board is trusted from the request.
        if (boardId is { } board)
        {
            Guid? targetGroup = null;
            switch (action.Type)
            {
                case AutomationActionConfigs.Types.MoveItem:
                    // AU-1: the board-scoped shape moves the triggering item; a fixed item is gone.
                    if (AutomationMoveItemConfiguration.TryParse(action.Configuration, out _, out _)
                        || !AutomationMoveItemConfiguration.TryParseTarget(action.Configuration, out var group))
                    {
                        throw new DomainBusinessRuleException(
                            AutomationRuleCodes.Automation_ActionValidator_InvalidMoveItemJson,
                            "A board rule's MoveItem action takes a target group only, not a fixed item.");
                    }

                    targetGroup = group;
                    break;
                case AutomationActionConfigs.Types.ChangeStatus:
                    await _workActions.EnsureBoardGroupAsync(board, null, principal, cancellationToken);
                    if (!AutomationActionConfigs.TryParseChangeStatus(action.Configuration, out var optionId))
                        throw Invalid("ChangeStatus needs a status option.");
                    await _workActions.EnsureStatusOptionAsync(board, optionId, principal, cancellationToken);
                    return;
                case AutomationActionConfigs.Types.UpdateField:
                    await _workActions.EnsureBoardGroupAsync(board, null, principal, cancellationToken);
                    if (!AutomationActionConfigs.TryParseUpdateField(action.Configuration, out var fieldId, out var valueJson))
                        throw Invalid("UpdateField needs a field and a value.");
                    await _workActions.EnsureFieldValueAsync(board, fieldId, valueJson, principal, cancellationToken);
                    return;
                case AutomationActionConfigs.Types.AssignPerson:
                    await _workActions.EnsureBoardGroupAsync(board, null, principal, cancellationToken);
                    if (!AutomationActionConfigs.TryParseAssign(action.Configuration, out var assignee))
                        throw Invalid("AssignPerson needs a member.");
                    await _workActions.EnsureWorkspaceMemberAsync(assignee, principal, cancellationToken);
                    return;
                case AutomationActionConfigs.Types.NotifyMember:
                    await _workActions.EnsureBoardGroupAsync(board, null, principal, cancellationToken);
                    if (!AutomationActionConfigs.TryParseNotify(action.Configuration, out var notified, out _))
                        throw Invalid("NotifyMember needs a member.");
                    await _workActions.EnsureWorkspaceMemberAsync(notified, principal, cancellationToken);
                    return;
                case AutomationActionConfigs.Types.SendEmail:
                    await _workActions.EnsureBoardGroupAsync(board, null, principal, cancellationToken);
                    if (!AutomationActionConfigs.TryParseEmail(action.Configuration, out var recipient, out _, out _))
                        throw Invalid("SendEmail needs a member and a subject.");
                    await _workActions.EnsureWorkspaceMemberAsync(recipient, principal, cancellationToken);
                    return;
                default:
                    throw Invalid($"The action '{action.Type}' is not available for a board rule.");
            }

            await _workActions.EnsureBoardGroupAsync(board, targetGroup, principal, cancellationToken);
            return;
        }

        if (string.Equals(action.Type, AutomationActionConfigs.Types.SlackMessage, StringComparison.OrdinalIgnoreCase))
        {
            // A Slack action names a connection of this workspace that can post now; the send checks it again.
            if (!AutomationActionConfigs.TryParseSlackMessage(action.Configuration, out var connectionId, out _, out _))
                throw Invalid("SlackMessage needs a connection, a channel and a text.");
            // A host without the Slack check refuses the action rather than saving it unchecked.
            if (_slackConnections is null) throw Invalid("Slack actions are not available on this host.");
            var code = await _slackConnections.CheckUsableAsync(workspaceId, connectionId, cancellationToken);
            if (code is not null) throw new DomainBusinessRuleException(code, SlackRefusal(code));
            return;
        }

        if (!isMoveItem)
        {
            return;
        }

        if (!AutomationMoveItemConfiguration.TryParse(action.Configuration, out var itemId, out var targetGroupId))
        {
            throw new DomainBusinessRuleException(
                AutomationRuleCodes.Automation_ActionValidator_InvalidMoveItemJson,
                "MoveItem action configuration is invalid.");
        }

        await _workActions.EnsureMoveItemAllowedAsync(itemId, targetGroupId, principal, cancellationToken);
    }

    /// <summary>
    /// Validates the whole rule for its executor: every action, and every condition's targets
    /// (a board rule only; conditions read the triggering item, which a workspace rule has none of).
    /// </summary>
    public async Task EnsureRuleAsync(
        Guid accountId,
        Guid workspaceId,
        Guid executorUserId,
        AutomationConfiguration configuration,
        Guid? boardId,
        CancellationToken cancellationToken)
    {
        foreach (var action in configuration.Actions)
        {
            await EnsureCanExecuteAsync(accountId, workspaceId, executorUserId, action, cancellationToken, boardId);
        }

        if (configuration.Condition is null)
        {
            return;
        }

        if (boardId is not { } board
            || !AutomationConditions.TryParse(configuration.Condition.RawJson, out var conditions))
        {
            throw Invalid("Conditions are only available on a board rule and must be well formed.");
        }

        var principal = new AutomationPrincipal(accountId, executorUserId, workspaceId);
        foreach (var (_, condition) in conditions.Tests())
        {
            await EnsureConditionTargetAsync(board, condition, principal, cancellationToken);
        }
    }

    /// <summary>What a condition names must exist for the executor; raises the target-owned NotFound or Forbidden.</summary>
    private async Task EnsureConditionTargetAsync(
        Guid board, AutomationCondition condition, AutomationPrincipal principal, CancellationToken cancellationToken)
    {
        switch (condition.Kind)
        {
            case "group":
                await _workActions.EnsureBoardGroupAsync(board, condition.GroupId, principal, cancellationToken);
                break;
            case "status":
                await _workActions.EnsureStatusOptionAsync(board, condition.OptionId!.Value, principal, cancellationToken);
                break;
            case "field":
                await _workActions.EnsureFieldValueAsync(board, condition.FieldId!.Value, condition.ValueJson!, principal, cancellationToken);
                break;
            case "actor":
                await _workActions.EnsureWorkspaceMemberAsync(condition.UserId!.Value, principal, cancellationToken);
                break;
            case "team":
                var teamId = condition.TeamId!.Value;
                if (_teams is null || !(await _teams.ActiveTeamIdsAsync(principal.WorkspaceId, [teamId], cancellationToken)).Contains(teamId))
                    throw new NotFoundException("Team", teamId);
                break;
        }
    }

    /// <summary>
    /// UC-AUT-B05: proves the runner still edits the rule's board in the workspace (the board proof the enable path
    /// runs first). Raises the target-owned Forbidden/NotFound errors.
    /// </summary>
    public Task EnsureBoardEditableAsync(
        Guid accountId, Guid workspaceId, Guid executorUserId, Guid boardId, CancellationToken cancellationToken) =>
        _workActions.EnsureBoardGroupAsync(
            boardId, null, new AutomationPrincipal(accountId, executorUserId, workspaceId), cancellationToken);

    /// <summary>
    /// UC-AUT-D10: checks every action, condition and the trigger's group, and returns each target that is
    /// archived or deleted (a not-found from the target context) instead of stopping at the first. Authority
    /// refusals (forbidden) and malformed configuration still throw, as in <see cref="EnsureRuleAsync"/>.
    /// </summary>
    public async Task<IReadOnlyList<AutomationBrokenReference>> FindBrokenReferencesAsync(
        Guid accountId,
        Guid workspaceId,
        Guid executorUserId,
        AutomationConfiguration configuration,
        Guid? boardId,
        string? triggerConfiguration,
        CancellationToken cancellationToken)
    {
        var broken = new List<AutomationBrokenReference>();
        var principal = new AutomationPrincipal(accountId, executorUserId, workspaceId);

        var actions = configuration.Actions;
        for (var i = 0; i < actions.Count; i++)
        {
            try
            {
                await EnsureCanExecuteAsync(accountId, workspaceId, executorUserId, actions[i], cancellationToken, boardId);
            }
            catch (NotFoundException)
            {
                broken.Add(ReferenceOf(actions[i], boardId, $"actions[{i}]"));
            }
        }

        if (boardId is { } board && AutomationTriggerFilter.TryReadGroup(triggerConfiguration, out var triggerGroup))
        {
            try
            {
                await _workActions.EnsureBoardGroupAsync(board, triggerGroup, principal, cancellationToken);
            }
            catch (NotFoundException)
            {
                broken.Add(new AutomationBrokenReference("group", triggerGroup, "trigger.groupId"));
            }
        }

        if (configuration.Condition is null || boardId is not { } conditionBoard
            || !AutomationConditions.TryParse(configuration.Condition.RawJson, out var conditions))
        {
            return broken;
        }

        foreach (var (index, condition) in conditions.Tests())
        {
            try
            {
                await EnsureConditionTargetAsync(conditionBoard, condition, principal, cancellationToken);
            }
            catch (NotFoundException)
            {
                // The position is the top-level entry: a test inside a group is reported at its group.
                var field = $"conditions[{index}]";
                broken.Add(condition.Kind switch
                {
                    "group" => new AutomationBrokenReference("group", condition.GroupId ?? Guid.Empty, field),
                    "status" => new AutomationBrokenReference("option", condition.OptionId ?? Guid.Empty, field),
                    "actor" => new AutomationBrokenReference("person", condition.UserId ?? Guid.Empty, field),
                    "team" => new AutomationBrokenReference("team", condition.TeamId ?? Guid.Empty, field),
                    _ => new AutomationBrokenReference("field", condition.FieldId ?? Guid.Empty, field),
                });
            }
        }

        return broken;
    }

    private static AutomationBrokenReference ReferenceOf(AutomationActionDefinition action, Guid? boardId, string field)
    {
        var kind = "board";
        var id = boardId ?? Guid.Empty;
        switch (action.Type)
        {
            case AutomationActionConfigs.Types.MoveItem when AutomationMoveItemConfiguration.TryParseTarget(action.Configuration, out var group):
                (kind, id) = ("group", group);
                break;
            case AutomationActionConfigs.Types.ChangeStatus when AutomationActionConfigs.TryParseChangeStatus(action.Configuration, out var option):
                (kind, id) = ("option", option);
                break;
            case AutomationActionConfigs.Types.UpdateField when AutomationActionConfigs.TryParseUpdateField(action.Configuration, out var fieldId, out _):
                (kind, id) = ("field", fieldId);
                break;
            case AutomationActionConfigs.Types.AssignPerson when AutomationActionConfigs.TryParseAssign(action.Configuration, out var assignee):
                (kind, id) = ("member", assignee);
                break;
            case AutomationActionConfigs.Types.NotifyMember when AutomationActionConfigs.TryParseNotify(action.Configuration, out var notified, out _):
                (kind, id) = ("member", notified);
                break;
            case AutomationActionConfigs.Types.SendEmail when AutomationActionConfigs.TryParseEmail(action.Configuration, out var recipient, out _, out _):
                (kind, id) = ("member", recipient);
                break;
        }

        return new AutomationBrokenReference(kind, id, field);
    }

    private static string SlackRefusal(string code) => code switch
    {
        AutomationRuleCodes.Automation_Action_SlackConnectionNotFound => "The Slack connection is not in this workspace.",
        AutomationRuleCodes.Automation_Action_SlackConnectionNotActive => "The Slack connection is not active; reconnect it or choose another.",
        AutomationRuleCodes.Automation_Action_SlackConnectionExpired => "The Slack connection has expired; reconnect it or choose another.",
        _ => "The Slack connection was not granted chat:write; reconnect it to grant it.",
    };

    private static DomainBusinessRuleException Invalid(string message) =>
        new(AutomationRuleCodes.Automation_Action_InvalidConfigJson, message);
}
