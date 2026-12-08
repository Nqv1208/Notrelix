using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.Application.Features.Automation.Rules.Commands.SetAutomationRuleRunner;

/// <summary>
/// UC-AUT-E04: names the person a rule runs as, without editing its definition. The new runner must hold every
/// action's permission on its targets now (the same proof an edit asks of its editor), the change is a new rule
/// version, and the caller quotes the version it read so a stale screen is refused with a 412. Naming the current
/// runner is a no-op. Authorization follows the other rule commands: a caller managing a board names it (ManageBoard
/// there, and the rule must be that board's, and the board path never touches a rule that reaches an integration);
/// otherwise workspace settings.
/// </summary>
[IdempotencyOperation("automation.rules.set-runner.v1")]
public record SetAutomationRuleRunnerCommand(Guid AutomationRuleId, Guid RunnerUserId, long ExpectedVersion, Guid? BoardId = null)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IIdempotentRequest
{
    public ResourceRef Resource => BoardId is { } board
        ? ResourceRef.Create(ResourceKind.Create("work-management.board"), board)
        : ResourceRef.Create(ResourceKind.Create("automation.rule"), AutomationRuleId);
    public PermissionAction Action => BoardId is null ? PermissionAction.ManageAutomation : PermissionAction.ManageBoard;
}

public sealed class SetAutomationRuleRunnerCommandValidator : AbstractValidator<SetAutomationRuleRunnerCommand>
{
    public SetAutomationRuleRunnerCommandValidator()
    {
        RuleFor(x => x.AutomationRuleId).NotEmpty();
        RuleFor(x => x.RunnerUserId).NotEmpty();
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}

public class SetAutomationRuleRunnerCommandHandler : IRequestHandler<SetAutomationRuleRunnerCommand, Result>
{
    private readonly IAutomationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly AutomationExecutorAuthority _authority;
    private readonly IAuditService _audit;

    public SetAutomationRuleRunnerCommandHandler(
        IAutomationDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider clock,
        AutomationExecutorAuthority authority,
        IAuditService audit)
    {
        _audit = audit;
        _context = context;
        _requestContext = requestContext;
        _clock = clock;
        _authority = authority;
    }

    public async Task<Result> Handle(SetAutomationRuleRunnerCommand request, CancellationToken cancellationToken)
    {
        var rule = await _context.AutomationRules
            .FirstOrDefaultAsync(item => item.Id == request.AutomationRuleId, cancellationToken);
        if (rule is null || rule.IsRemoved) throw new NotFoundException(nameof(AutomationRule), request.AutomationRuleId);

        // Fail closed: authority was proven on the named board, so the rule must be that board's,
        // and the board path never touches a rule that reaches an integration.
        if (request.BoardId is { } claimedBoard)
        {
            if (rule.BoardId != claimedBoard)
                throw new NotFoundException(nameof(AutomationRule), request.AutomationRuleId);
            if (rule.Configuration.Actions.Any(a => AutomationActionKinds.IsIntegration(a.Type)))
                throw new ForbiddenException("Changing the runner of a rule with an integration action needs permission to manage integrations.");
        }

        if (rule.ConfigurationVersion != request.ExpectedVersion)
            throw new PreconditionFailedException(
                "The rule was changed by someone else. Reload it and try again.",
                "automation.rule.version-conflict",
                request.ExpectedVersion,
                rule.ConfigurationVersion);

        // The new runner must hold every action's permission on its targets now; a person who cannot is refused.
        if (rule.ExecutorUserId != request.RunnerUserId)
            await _authority.EnsureRuleAsync(
                _requestContext.RequireAccountId(), rule.WorkspaceId, request.RunnerUserId, rule.Configuration, rule.BoardId, cancellationToken);

        var before = AutomationRuleAudit.Capture(rule);
        var versionBefore = rule.ConfigurationVersion;
        rule.ChangeRunner(request.RunnerUserId, _requestContext.UserId, _clock.UtcNow);
        if (rule.ConfigurationVersion != versionBefore)
            await AutomationRuleAudit.RecordAsync(
                _audit, rule, _requestContext.UserId, AutomationRuleAudit.RunnerChanged, before, cancellationToken);
        return Result.Success();
    }
}
