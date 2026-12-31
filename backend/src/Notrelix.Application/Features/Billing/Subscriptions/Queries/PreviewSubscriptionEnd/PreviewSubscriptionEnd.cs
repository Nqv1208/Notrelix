using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Public.RuleSlots;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Entitlements.Services;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Subscriptions.Queries.PreviewSubscriptionEnd;

/// <summary>
/// One capability that will not fit when the paid plan ends. Included with a limit: <see cref="Used"/> is above
/// <see cref="Limit"/> by <see cref="Over"/>. Not included: the account has it now and the next plan does not, so there is no limit
/// to be over.
/// </summary>
public sealed record SubscriptionEndEffectDto(
    string Code, bool IsIncluded, int? Limit, decimal Used, decimal? Over, SubscriptionEndItemsDto? Items = null);

/// <summary>
/// The plan the account falls back to when its paid plan ends, the day that happens (null when no paid plan is running) and what
/// will not fit then. Usage is the one of now. Nothing is removed at the end: only new use of what is listed is refused.
/// </summary>
public sealed record SubscriptionEndPreviewDto(
    string PlanCode,
    string PlanName,
    DateTimeOffset? EndsAt,
    IReadOnlyList<SubscriptionEndEffectDto> Effects);

/// <summary>
/// Reads what the end of the paid plan would mean, before anybody asks for it: with a <see cref="PlanCode"/>, what a move to that
/// lower paid plan would mean. Changes nothing. Only who holds ViewBilling reads it
/// (the Owner; a custom role may add the right).
/// </summary>
public sealed record PreviewSubscriptionEndQuery(Guid WorkspaceId, string? PlanCode = null)
    : IQuery<Result<SubscriptionEndPreviewDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class PreviewSubscriptionEndQueryHandler(
    BillingPlanResolver plans,
    BillingPlanCatalogReader catalog,
    BillingLimitResolver limits,
    IBillingCapabilityFacts facts,
    IBillingUsageReader usage,
    SubscriptionEndItemsReader items,
    IAccountRuleSlotFacts rules,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock,
    IBillingSubscriptionProvider provider)
    : IRequestHandler<PreviewSubscriptionEndQuery, Result<SubscriptionEndPreviewDto>>
{
    public async Task<Result<SubscriptionEndPreviewDto>> Handle(PreviewSubscriptionEndQuery request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        var running = await plans.ResolveSubscriptionAsync(accountId, cancellationToken);
        BillingPlanDefinition? next;
        if (request.PlanCode is null)
        {
            next = await catalog.GetDefaultAsync(cancellationToken);
        }
        else
        {
            var current = await plans.ResolveAsync(accountId, cancellationToken);
            next = LowerPlans.Of(current, await catalog.ListSellableAsync(cancellationToken), provider)
                .FirstOrDefault(p => p.Code == request.PlanCode);
            if (next is null)
                return Result<SubscriptionEndPreviewDto>.Failure(
                    BillingOperationDto.Rejected(BillingOperationRequestOutcome.NotALowerPlan).TypedErrors);
        }
        var endsAt = running is null || running.Tier == SubscriptionTier.Free ? (DateTimeOffset?)null : running.CurrentPeriodEnd;

        var effects = new List<SubscriptionEndEffectDto>();
        foreach (var code in BillingCapabilityCode.All)
        {
            var now = await facts.GetCapabilityAsync(accountId, request.WorkspaceId, code, requestedAmount: 0, cancellationToken);
            // The usage ledger is read under the caller's row visibility, which misses rules of workspaces they do not hold.
            var used = code switch
            {
                BillingCapabilityCode.StorageGb => await usage.StorageUsedGbAsync(accountId, request.WorkspaceId, cancellationToken),
                BillingCapabilityCode.AutomationRule => (await rules.ListAsync(accountId, request.WorkspaceId, cancellationToken)).Count,
                _ => now?.Used ?? 0,
            };
            var then = await limits.ResolveOnPlanAsync(
                accountId, request.WorkspaceId, code, next, endsAt ?? clock.UtcNow, cancellationToken);

            if (!then.IsIncluded)
            {
                if (now is { } held && (held.IsAvailable || held.Limit > 0))
                    effects.Add(new SubscriptionEndEffectDto(code, IsIncluded: false, Limit: null, used, Over: null));
            }
            else if (then.Max is { } max && used > max)
            {
                var named = await items.ReadAsync(
                    accountId, request.WorkspaceId, code, (int)Math.Ceiling(used - max), cancellationToken);
                effects.Add(new SubscriptionEndEffectDto(code, IsIncluded: true, max, used, used - max, named));
            }
        }

        return Result<SubscriptionEndPreviewDto>.Success(new SubscriptionEndPreviewDto(next.Code, next.Name, endsAt, effects));
    }
}
