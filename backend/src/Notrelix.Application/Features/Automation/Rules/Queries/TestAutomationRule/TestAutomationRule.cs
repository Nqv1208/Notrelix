using Notrelix.Application.Features.Workspaces.Public.Teams;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Application.Features.Automation.Rules.Queries.TestAutomationRule;

/// <summary>
/// UC-AUT-G06: a dry run of a saved rule for a sample item. It answers which steps would run, as if the rule's trigger
/// fired for that item now, and never creates an execution, dispatches, writes or changes the rule: it is a read. The rule
/// need not be on. What stops a rule (the same findings as the check before turning it on) and the rule's conditions read
/// on the item as the rule's runner are reported, never raised. A board rule needs the item and the item must be on that
/// board; a workspace rule has no item. Authorization is the check's: a caller managing a board names it (ManageBoard
/// there, and the rule must be that board's); otherwise workspace settings.
/// </summary>
public record TestAutomationRuleQuery(Guid AutomationRuleId, Guid? ItemId = null, Guid? BoardId = null)
    : IQuery<Result<AutomationRuleTestDto>>, IAuthenticatedRequest, IReadRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => BoardId is null ? PermissionAction.ManageAutomation : PermissionAction.ManageBoard;
    public ResourceRef Resource => BoardId is { } board
        ? ResourceRef.Create(ResourceKind.Create("work-management.board"), board)
        : ResourceRef.Create(ResourceKind.Create("automation.rule"), AutomationRuleId);
}

public sealed class TestAutomationRuleQueryHandler : IRequestHandler<TestAutomationRuleQuery, Result<AutomationRuleTestDto>>
{
    private readonly IAutomationDbContext _context;
    private readonly AutomationExecutorAuthority _authority;
    private readonly IWorkActionPort _workActions;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly ITeamMembershipFacts? _teams;

    public TestAutomationRuleQueryHandler(
        IAutomationDbContext context, AutomationExecutorAuthority authority, IWorkActionPort workActions,
        ICurrentRequestContext requestContext, IDateTimeProvider clock, ITeamMembershipFacts? teams = null)
    {
        _requestContext = requestContext;
        _clock = clock;
        _teams = teams;
        _context = context;
        _authority = authority;
        _workActions = workActions;
    }

    public async Task<Result<AutomationRuleTestDto>> Handle(TestAutomationRuleQuery request, CancellationToken cancellationToken)
    {
        var rule = await _context.AutomationRules.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == request.AutomationRuleId, cancellationToken);
        if (rule is null || rule.IsRemoved) throw new NotFoundException(nameof(AutomationRule), request.AutomationRuleId);

        // Fail closed: authority was proven on the named board, so the rule must be that board's.
        if (request.BoardId is { } claimedBoard && rule.BoardId != claimedBoard)
            throw new NotFoundException(nameof(AutomationRule), request.AutomationRuleId);

        var principal = new AutomationPrincipal(rule.AccountId, rule.ExecutorUserId ?? Guid.Empty, rule.WorkspaceId);
        if (rule.BoardId is { } boardId)
        {
            if (request.ItemId is not { } itemId)
                throw new DomainBusinessRuleException(AutomationRuleCodes.Automation_Test_ItemRequired, "Choose a sample item to test this rule on.");
            await _workActions.EnsureItemOnBoardAsync(itemId, boardId, principal, cancellationToken);
        }

        var actions = rule.Configuration.Actions;
        AutomationRuleTestDto Report(string outcome, IReadOnlyList<AutomationRuleCheckItemDto> problems) => new(
            outcome,
            problems,
            actions.Select((action, index) => new AutomationRuleTestStepDto(
                index, action.Type, outcome == WouldRun ? "would-run" : "not-run")).ToList());

        var problems = await AutomationRuleProblems.FindAsync(rule, _authority, cancellationToken);
        if (problems.Count > 0) return Result<AutomationRuleTestDto>.Success(Report("blocked", problems));

        if (rule.Configuration.Condition is not null && rule.BoardId is { } board && request.ItemId is { } sample)
        {
            if (!AutomationConditions.TryParse(rule.Configuration.Condition.RawJson, out var conditions))
                return Result<AutomationRuleTestDto>.Success(Report("conditions-unevaluable", []));
            try
            {
                var facts = await _workActions.GetItemFactsAsync(sample, board, principal, cancellationToken);
                // The person testing stands in for the person who would cause the trigger.
                if (!await AutomationConditions.HoldsAsync(
                        conditions, facts, _requestContext.UserId, _clock.UtcNow, rule.WorkspaceId, _teams, cancellationToken))
                    return Result<AutomationRuleTestDto>.Success(Report("conditions-not-met", []));
            }
            catch (Exception ex) when (ex is NotFoundException or ForbiddenException)
            {
                return Result<AutomationRuleTestDto>.Success(Report("conditions-unevaluable", []));
            }
        }

        return Result<AutomationRuleTestDto>.Success(Report(WouldRun, []));
    }

    private const string WouldRun = "would-run";
}
