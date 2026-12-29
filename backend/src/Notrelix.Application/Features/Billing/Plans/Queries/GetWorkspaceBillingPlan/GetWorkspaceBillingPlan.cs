using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Sales.Commands.RequestEnterpriseContact;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Plans.Queries.GetWorkspaceBillingPlan;

/// <summary>One capability limit of a plan; a null limit with IsUnlimited true means no cap.</summary>
public sealed record BillingPlanLimitDto(string Code, bool IsUnlimited, int? Limit);

/// <summary>
/// What a revision costs: the price per member per period in the plan's currency (whole units for a currency without a minor
/// unit). It belongs to the revision, so it never changes under an account that was sold it.
/// </summary>
public sealed record BillingPlanPriceDto(decimal Amount, string Currency, string Period);

/// <summary>
/// A plan revision of the catalog with its price and capability limits. <see cref="ContractPriced"/> plans have no list
/// price: the account asks sales instead of buying.
/// </summary>
public sealed record BillingPlanDto(
    string Code,
    string Name,
    string Tier,
    int Revision,
    BillingPlanPriceDto Price,
    bool ContractPriced,
    IReadOnlyList<BillingPlanLimitDto> Limits);

/// <summary>The account's open contact-sales request, if any.</summary>
public sealed record BillingSalesRequestDto(DateTimeOffset RequestedAt);

/// <summary>
/// The provider-owned state of the account's subscription. Null when the account has no subscription in its period.
/// <see cref="PaymentFailing"/> is true while the provider reports the subscription as past due.
/// </summary>
public sealed record BillingSubscriptionStateDto(
    string Status,
    DateTimeOffset CurrentPeriodEnd,
    bool CancelAtPeriodEnd,
    bool PaymentFailing);

/// <summary>
/// The plan the workspace's account is on, the catalog's sellable plans and the subscription state. A plan change is made by the
/// platform operator, never from a tenant session, so the answer carries no change right.
/// </summary>
public sealed record WorkspaceBillingPlanDto(
    BillingPlanDto CurrentPlan,
    IReadOnlyList<BillingPlanDto> AvailablePlans,
    BillingSubscriptionStateDto? Subscription,
    BillingSalesRequestDto? SalesRequest);

/// <summary>
/// Reads the account's plan for a workspace. Only who holds ViewBilling reads it (the Owner; a custom role may add the right).
/// </summary>
public record GetWorkspaceBillingPlanQuery(Guid WorkspaceId)
    : IQuery<Result<WorkspaceBillingPlanDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public static class BillingPlanMapper
{
    public static BillingPlanDto ToDto(BillingPlanDefinition plan) => new(
        plan.Code,
        plan.Name,
        plan.Tier.ToString(),
        plan.Revision,
        new BillingPlanPriceDto(plan.PriceAmount, plan.Currency, plan.Period.ToString()),
        plan.Code == BillingPlanCatalogReader.ContractFamily,
        plan.Limits
            .Select(l => new BillingPlanLimitDto(l.Key, l.Value is null, l.Value))
            .ToList());
}

public class GetWorkspaceBillingPlanQueryHandler
    : IRequestHandler<GetWorkspaceBillingPlanQuery, Result<WorkspaceBillingPlanDto>>
{
    private readonly BillingPlanResolver _resolver;
    private readonly BillingPlanCatalogReader _catalog;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IBillingDbContext _context;
    private readonly IDateTimeProvider _clock;

    public GetWorkspaceBillingPlanQueryHandler(
        BillingPlanResolver resolver, BillingPlanCatalogReader catalog, ICurrentRequestContext requestContext,
        IBillingDbContext context, IDateTimeProvider clock)
    {
        _resolver = resolver;
        _catalog = catalog;
        _requestContext = requestContext;
        _context = context;
        _clock = clock;
    }

    public async Task<Result<WorkspaceBillingPlanDto>> Handle(
        GetWorkspaceBillingPlanQuery request, CancellationToken cancellationToken)
    {
        var accountId = _requestContext.RequireAccountId();
        var plan = await _resolver.ResolveAsync(accountId, cancellationToken);
        var available = await _catalog.ListSellableAsync(cancellationToken);
        var subscription = await _resolver.ResolveSubscriptionAsync(accountId, cancellationToken);

        var state = subscription is null
            ? null
            : new BillingSubscriptionStateDto(
                subscription.Status.ToString(),
                subscription.CurrentPeriodEnd,
                subscription.CancelAtPeriodEnd,
                subscription.Status == SubscriptionStatus.PastDue);

        var windowStart = _clock.UtcNow.AddDays(-RequestEnterpriseContactCommandHandler.OpenWindowDays);
        var requestedAt = await _context.SalesRequests.AsNoTracking()
            .Where(r => r.AccountId == accountId && r.PlanFamily == BillingPlanCatalogReader.ContractFamily && r.RequestedAt > windowStart)
            .OrderByDescending(r => r.RequestedAt)
            .Select(r => (DateTimeOffset?)r.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return Result<WorkspaceBillingPlanDto>.Success(new WorkspaceBillingPlanDto(
            BillingPlanMapper.ToDto(plan),
            available.Select(BillingPlanMapper.ToDto).ToList(),
            state,
            requestedAt is { } at ? new BillingSalesRequestDto(at) : null));
    }
}
