using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.Application.Features.Automation.Rules.Queries.CheckAutomationRule;

/// <summary>
/// UC-AUT-E07: the read-only check a person runs before turning a rule on. It lists what would refuse the enable
/// (an invalid definition, no runner, a runner who lost the permission, an archived or deleted target) without
/// changing anything; the check inside the enable handler stays the authority. Authorization is the list's: a
/// caller managing a board names it (ManageBoard there, and the rule must be that board's); otherwise workspace settings.
/// </summary>
public record CheckAutomationRuleQuery(Guid AutomationRuleId, Guid? BoardId = null)
    : IQuery<Result<AutomationRuleCheckDto>>, IAuthenticatedRequest, IReadRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => BoardId is null ? PermissionAction.ManageAutomation : PermissionAction.ManageBoard;
    public ResourceRef Resource => BoardId is { } board
        ? ResourceRef.Create(ResourceKind.Create("work-management.board"), board)
        : ResourceRef.Create(ResourceKind.Create("automation.rule"), AutomationRuleId);
}

public class CheckAutomationRuleQueryHandler : IRequestHandler<CheckAutomationRuleQuery, Result<AutomationRuleCheckDto>>
{
    private readonly IAutomationDbContext _context;
    private readonly AutomationExecutorAuthority _authority;

    public CheckAutomationRuleQueryHandler(IAutomationDbContext context, AutomationExecutorAuthority authority)
    {
        _context = context;
        _authority = authority;
    }

    public async Task<Result<AutomationRuleCheckDto>> Handle(CheckAutomationRuleQuery request, CancellationToken cancellationToken)
    {
        var rule = await _context.AutomationRules.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == request.AutomationRuleId, cancellationToken);
        if (rule is null || rule.IsRemoved) throw new NotFoundException(nameof(AutomationRule), request.AutomationRuleId);

        // Fail closed: authority was proven on the named board, so the rule must be that board's.
        if (request.BoardId is { } claimedBoard && rule.BoardId != claimedBoard)
            throw new NotFoundException(nameof(AutomationRule), request.AutomationRuleId);

        var items = await AutomationRuleProblems.FindAsync(rule, _authority, cancellationToken);

        return Result<AutomationRuleCheckDto>.Success(new AutomationRuleCheckDto(items));
    }
}
