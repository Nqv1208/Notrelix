using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Rules.Services;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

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

        var items = new List<AutomationRuleCheckItemDto>();

        if (AutomationRuleInvalidity.CodeOf(rule) is { } invalid)
            items.Add(new AutomationRuleCheckItemDto("invalid-configuration", AutomationRuleCheckItemDto.Blocking, Detail: invalid));

        if (!rule.HasExecutor)
        {
            items.Add(new AutomationRuleCheckItemDto("no-runner", AutomationRuleCheckItemDto.Blocking));
        }
        else
        {
            try
            {
                var broken = await _authority.FindBrokenReferencesAsync(
                    rule.AccountId,
                    rule.WorkspaceId,
                    rule.ExecutorUserId!.Value,
                    rule.Configuration,
                    rule.BoardId,
                    rule.Configuration.Trigger.Configuration,
                    cancellationToken);
                items.AddRange(broken.Select(reference => new AutomationRuleCheckItemDto(
                    "broken-reference", AutomationRuleCheckItemDto.Blocking, reference.Kind, reference.Id, reference.Field)));
            }
            catch (ForbiddenException)
            {
                // The runner no longer holds what an action needs: the enable would refuse the same way.
                items.Add(new AutomationRuleCheckItemDto("runner-lost-access", AutomationRuleCheckItemDto.Blocking));
            }
            catch (DomainBusinessRuleException ex)
            {
                // A definition the authority cannot read (for example a malformed action) is the rule's own fault.
                if (items.All(item => item.Code != "invalid-configuration"))
                    items.Add(new AutomationRuleCheckItemDto("invalid-configuration", AutomationRuleCheckItemDto.Blocking, Detail: ex.RuleCode));
            }
        }

        return Result<AutomationRuleCheckDto>.Success(new AutomationRuleCheckDto(items));
    }
}
