using Notrelix.Application.Common.Models;
using Notrelix.Domain.Automation;
using Notrelix.Application.Events.Automation;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.Executions.Services;
using Notrelix.Application.Features.Automation.Rules.Services;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Automation.Executions.Commands.RerunAutomationStep;

/// <summary>
/// UC-AUT-I03: a person reruns the step of a Failed execution that stopped it. The rerun is a new execution linked to the
/// original, and it is refused when the rule changed since that run: the original is never changed, the steps that already succeeded are
/// not run again, and the step and the steps after it run as the rule's runner. It needs the permission that edits the
/// rule (a caller managing a board names it, ManageBoard there and the rule must be that board's; otherwise workspace
/// settings, with integrations since the workspace path is the one that holds an n8n call). The rule must be enabled and
/// still valid now, a step is rerun at most <see cref="MaxRerunsPerStep"/> times, and only one rerun of it runs at a time.
/// The idempotency key returns the first result.
/// </summary>
[IdempotencyOperation("automation.executions.rerun-step.v1")]
public record RerunAutomationStepCommand(Guid AutomationRuleId, Guid AutomationExecutionId, int StepIndex, Guid? BoardId = null)
    : ICommand<Result<Guid>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IRequireAdditionalPermission, IIdempotentRequest
{
    public const int MaxRerunsPerStep = 3;

    public ResourceRef Resource => BoardId is { } board
        ? ResourceRef.Create(ResourceKind.Create("work-management.board"), board)
        : ResourceRef.Create(ResourceKind.Create("automation.rule"), AutomationRuleId);
    public PermissionAction Action => BoardId is null ? PermissionAction.ManageAutomation : PermissionAction.ManageBoard;

    /// <summary>The workspace path can hold an n8n call, which needs ManageIntegrations as creating and enabling it do.</summary>
    public IReadOnlyList<string> AdditionalActionNames => BoardId is null ? [nameof(PermissionAction.ManageIntegrations)] : [];
}

public sealed class RerunAutomationStepCommandValidator : AbstractValidator<RerunAutomationStepCommand>
{
    public RerunAutomationStepCommandValidator()
    {
        RuleFor(x => x.StepIndex).InclusiveBetween(0, 4);
    }
}

public class RerunAutomationStepCommandHandler : IRequestHandler<RerunAutomationStepCommand, Result<Guid>>
{
    private readonly IAutomationDbContext _context;
    private readonly IIntegrationEventCollector _events;
    private readonly IDateTimeProvider _clock;
    private readonly AutomationExecutorAuthority _authority;

    public RerunAutomationStepCommandHandler(
        IAutomationDbContext context,
        IIntegrationEventCollector events,
        IDateTimeProvider clock,
        AutomationExecutorAuthority authority)
    {
        _context = context;
        _events = events;
        _clock = clock;
        _authority = authority;
    }

    public async Task<Result<Guid>> Handle(RerunAutomationStepCommand request, CancellationToken cancellationToken)
    {
        var rule = await _context.AutomationRules
            .FirstOrDefaultAsync(item => item.Id == request.AutomationRuleId, cancellationToken);
        if (rule is null || rule.IsRemoved) throw new NotFoundException(nameof(AutomationRule), request.AutomationRuleId);

        // Fail closed: authority was proven on the named board, so the rule must be that board's,
        // and the board path never reruns a rule that reaches an integration.
        if (request.BoardId is { } claimedBoard)
        {
            if (rule.BoardId != claimedBoard)
                throw new NotFoundException(nameof(AutomationRule), request.AutomationRuleId);
            if (rule.Configuration.Actions.Any(a => AutomationActionKinds.IsIntegration(a.Type)))
                throw new ForbiddenException("Rerunning a rule with an integration action needs permission to manage integrations.");
        }

        var original = await _context.AutomationExecutions
            .FirstOrDefaultAsync(item => item.Id == request.AutomationExecutionId, cancellationToken);
        if (original is null || original.RuleId != rule.Id)
            throw new NotFoundException(nameof(AutomationExecution), request.AutomationExecutionId);

        // The checks below read the rule as it is now, so the snapshot that runs must be that same configuration.
        if (original.RuleVersion is null || original.RuleVersion != rule.ConfigurationVersion)
            throw Refused(AutomationRuleCodes.Automation_Rerun_NotRerunnable, "The rule changed since this run; run it again instead of rerunning a step.");

        // The step to rerun is the one the run stopped at: the first action that did not succeed.
        var snapshot = AutomationRuleSnapshot.TryDeserialize(original.ConfigurationSnapshot);
        var steps = AutomationExecutionProgress.Read(original.LastResponse) ?? [];
        var failedStep = snapshot is null
            ? -1
            : Enumerable.Range(0, snapshot.Actions.Count)
                .FirstOrDefault(index => !steps.Any(step => step.Index == index && step.Status == AutomationExecutionProgress.Succeeded), -1);
        if (original.Status != AutomationExecutionStatus.Failed
            || original.RerunOfExecutionId is not null
            || snapshot is null
            || failedStep != request.StepIndex)
            throw Refused(AutomationRuleCodes.Automation_Rerun_NotRerunnable, "Only the failed step of a failed run can be rerun.");

        // A board rule acts on the item of the fact; a run kept before the item was recorded cannot be rerun.
        if (snapshot.BoardId is not null && original.TriggerItemId is null
            || snapshot.Actions.Any(a => AutomationActionConfigs.ActsOnItem(a.Type)) && original.TriggerActorUserId is null)
            throw Refused(AutomationRuleCodes.Automation_Rerun_NotRerunnable, "This run did not keep the fact it needs to run again.");

        if (rule.Status != AutomationRuleStatus.Active)
            throw Refused(AutomationRuleCodes.Automation_Rerun_RuleNotActive, "Turn the rule on before rerunning a step.");
        if (AutomationRuleInvalidity.CodeOf(rule) is not null || !await IsRunnableNowAsync(rule, cancellationToken))
            throw Refused(AutomationRuleCodes.Automation_Rerun_RuleInvalid, "The rule is no longer valid for its runner; fix it before rerunning.");

        var earlier = await _context.AutomationExecutions.AsNoTracking()
            .Where(item => item.RerunOfExecutionId == original.Id && item.RerunStepIndex == request.StepIndex)
            .Select(item => item.Status)
            .ToListAsync(cancellationToken);
        if (earlier.Any(status => status is AutomationExecutionStatus.Queued or AutomationExecutionStatus.Running))
            throw Refused(AutomationRuleCodes.Automation_Rerun_InProgress, "A rerun of this step is already running.");
        if (earlier.Any(status => status == AutomationExecutionStatus.Succeeded))
            throw Refused(AutomationRuleCodes.Automation_Rerun_NotRerunnable, "This step was already rerun successfully.");
        if (earlier.Count >= RerunAutomationStepCommand.MaxRerunsPerStep)
            throw Refused(AutomationRuleCodes.Automation_Rerun_LimitReached, "A step can be rerun at most three times.");

        var now = _clock.UtcNow;
        // Deterministic per (run, step, attempt): two racing requests collide on the rule-and-trigger unique index.
        var triggerId = new Guid(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(
            $"rerun:{original.Id:N}:{request.StepIndex}:{earlier.Count}")));
        var rerun = AutomationExecution.CreateRerun(
            original,
            request.StepIndex,
            triggerId,
            AutomationExecutionProgress.Write(steps.Where(step => step.Index < request.StepIndex)),
            now);
        _context.AutomationExecutions.Add(rerun);

        var correlationId = Guid.CreateVersion7();
        if (snapshot.Actions[0].Type == AutomationActionConfigs.Types.Webhook)
        {
            _events.Add(new N8nDispatchRequestedV1(
                Guid.CreateVersion7(), rerun.Id, rule.Id, rule.AccountId, rule.WorkspaceId, now,
                correlationId, triggerId, original.CausationExecutionId));
        }
        else
        {
            _events.Add(new AutomationMoveItemRequestedV1(
                Guid.CreateVersion7(), rerun.Id, rule.Id, rule.AccountId, rule.WorkspaceId, original.TriggerActorUserId,
                now, correlationId, original.CausationExecutionId, original.TriggerItemId));
        }

        return Result<Guid>.Success(rerun.Id);
    }

    /// <summary>The runner still holds what every action needs and nothing the rule names is archived or deleted.</summary>
    private async Task<bool> IsRunnableNowAsync(AutomationRule rule, CancellationToken cancellationToken)
    {
        if (!rule.HasExecutor) return false;
        try
        {
            var broken = await _authority.FindBrokenReferencesAsync(
                rule.AccountId, rule.WorkspaceId, rule.ExecutorUserId!.Value, rule.Configuration, rule.BoardId,
                rule.Configuration.Trigger.Configuration, cancellationToken);
            return broken.Count == 0;
        }
        catch (Exception ex) when (ex is ForbiddenException or DomainBusinessRuleException)
        {
            return false;
        }
    }

    private static DomainBusinessRuleException Refused(string code, string message) => new(code, message);
}
