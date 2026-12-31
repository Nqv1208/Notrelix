using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Invoices;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Billing.Subscriptions.Commands.CancelSubscription;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Domain.Billing.Payments;
using Notrelix.Domain.Billing.Rules;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Subscriptions;

/// <summary>
/// The end of the subscription as the reader may act on it. <see cref="CanCancel"/> and <see cref="CanResume"/> are true only when
/// the request would be accepted now: the payment provider bills the subscription, no change is waited for, and the reader may
/// manage billing. <see cref="PendingChange"/> is <c>Cancel</c> or <c>Resume</c> while the provider has not reported the change yet.
/// </summary>
public sealed record BillingCancellationDto(
    bool CanManage, bool CanCancel, bool CanResume, DateTimeOffset? ScheduledAt, string? PendingChange, Guid? PendingOperationId);

/// <summary>A lower paid plan of the catalog, priced per member and period.</summary>
public sealed record BillingPlanOptionDto(string PlanCode, string PlanName, decimal PriceAmount, string Currency);

/// <summary>A move to a lower plan the payment provider confirmed, and when it happens.</summary>
public sealed record BillingScheduledPlanDto(string PlanCode, string PlanName, decimal PriceAmount, string Currency, DateTimeOffset At);

/// <summary>
/// Moving to a lower paid plan as the reader may act on it. <see cref="Options"/> is empty when a request would not be accepted now
/// or there is no lower plan to move to. <see cref="PendingChange"/> is <c>Schedule</c> or <c>Cancel</c> while the provider has not
/// answered yet.
/// </summary>
public sealed record BillingDowngradeDto(
    IReadOnlyList<BillingPlanOptionDto> Options, BillingScheduledPlanDto? Scheduled, bool CanCancel, string? PendingChange,
    Guid? PendingOperationId);

/// <summary>
/// An account whose payment is overdue. Everything keeps working; from <see cref="RestrictedFrom"/> on, no new member or guest can
/// join until the payment settles. Null dates mean the restriction is already in place with no recorded start.
/// </summary>
public sealed record BillingOverdueDto(
    DateTimeOffset? Since,
    DateTimeOffset? RestrictedFrom,
    bool NewMembersRefused,
    BillingOverdueInvoiceDto? Invoice,
    BillingOverdueCardDto? Card);

/// <summary>The newest invoice whose payment is owed. The two payment flags are those of the invoice reads.</summary>
public sealed record BillingOverdueInvoiceDto(
    Guid Id, string Number, DateTimeOffset IssuedAt, DateTimeOffset? DueAt, DateTimeOffset? LastPaymentFailedAt,
    decimal Total, string Currency, bool PaymentPending, bool CanPay);

/// <summary>The card payments are taken from. <see cref="Declined"/> is true when the last payment with it failed.</summary>
public sealed record BillingOverdueCardDto(string Brand, string Last4, bool Declined);

/// <summary>What the subscription read says beyond the plan: how the subscription may end, and what an overdue payment means.</summary>
public sealed class BillingStandingReader(
    IBillingDbContext db,
    BillingOverdueReader overdue,
    InvoicePaymentReader payments,
    IPaymentMethodStore cards,
    IRequestDescriptorRegistry descriptors,
    IAccessFactsProvider factsProvider,
    IAccessPolicyEvaluator policy,
    IExecutionContextReader executionContext,
    IDateTimeProvider clock,
    BillingPlanCatalogReader catalog,
    IBillingSubscriptionProvider provider)
{
    public async Task<BillingDowngradeDto> DowngradeAsync(
        Subscription? subscription, Guid workspaceId, CancellationToken cancellationToken)
    {
        var none = new BillingDowngradeDto([], null, false, null, null);
        if (subscription is not { ProviderSubscriptionId: not null }
            || subscription.Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired)
            return none;

        BillingScheduledPlanDto? scheduled = null;
        if (subscription.ScheduledPlanId is { } planId
            && await catalog.FindByIdAsync(planId, cancellationToken) is { } plan)
            scheduled = new(plan.Code, plan.Name, plan.PriceAmount, plan.Currency, subscription.ScheduledPlanAt!.Value);
        if (!await CanManageAsync(workspaceId, cancellationToken)) return none with { Scheduled = scheduled };

        var now = clock.UtcNow;
        var since = now - BillingOperation.SettlementWait;
        // The condition of ops.request_billing_plan_change_operation: a request without a known result is waited for.
        var pending = await db.BillingOperations.AsNoTracking()
            .Where(o => o.AccountId == subscription.AccountId && o.SubscriptionId == subscription.Id
                && (o.Kind == BillingOperationKind.PlanDowngrade || o.Kind == BillingOperationKind.PlanDowngradeCancel)
                && (o.Status == BillingOperationStatus.Pending
                    || o.Status == BillingOperationStatus.Unknown && o.RequestedAt > since))
            .OrderByDescending(o => o.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);
        var active = subscription.Status == SubscriptionStatus.Active && subscription.CurrentPeriodEnd > now;

        IReadOnlyList<BillingPlanOptionDto> options = [];
        if (pending is null && active && !subscription.CancelAtPeriodEnd
            && await catalog.FindByIdAsync(subscription.PlanId, cancellationToken) is { } current)
            options = [.. LowerPlans.Of(current, await catalog.ListSellableAsync(cancellationToken), provider)
                .Where(p => p.Code != scheduled?.PlanCode)
                .Select(p => new BillingPlanOptionDto(p.Code, p.Name, p.PriceAmount, p.Currency))];

        return new BillingDowngradeDto(
            options,
            scheduled,
            pending is null && scheduled is not null && (active || subscription.Status == SubscriptionStatus.PastDue),
            pending?.Kind switch
            {
                BillingOperationKind.PlanDowngrade => "Schedule",
                BillingOperationKind.PlanDowngradeCancel => "Cancel",
                _ => null,
            },
            pending?.Id);
    }

    public async Task<BillingCancellationDto> CancellationAsync(
        Subscription? subscription, Guid workspaceId, CancellationToken cancellationToken)
    {
        var canManage = await CanManageAsync(workspaceId, cancellationToken);
        if (subscription is not { ProviderSubscriptionId: not null }) return new BillingCancellationDto(canManage, false, false, null, null, null);

        var now = clock.UtcNow;
        var since = now - BillingOperation.SettlementWait;
        var latest = await db.BillingOperations.AsNoTracking()
            .Where(o => o.AccountId == subscription.AccountId && o.SubscriptionId == subscription.Id
                && (o.Status == BillingOperationStatus.Pending || o.RequestedAt > since))
            .OrderByDescending(o => o.RequestedAt)
            .ToListAsync(cancellationToken);
        var pending = latest.FirstOrDefault(o => o.AwaitsCancellationChange(subscription, now));

        // The condition of ops.request_billing_subscription_operation: a period that is over has nothing left to end or keep.
        var open = SubscriptionStatusTransitions.CanScheduleCancellation(subscription.Status)
            && (subscription.CurrentPeriodEnd > now || subscription.Status == SubscriptionStatus.PastDue);
        // ops.request_billing_subscription_operation also waits for a move to a lower plan that has no known result.
        var moving = await db.BillingOperations.AsNoTracking().AnyAsync(
            o => o.AccountId == subscription.AccountId && o.SubscriptionId == subscription.Id
                && (o.Kind == BillingOperationKind.PlanDowngrade || o.Kind == BillingOperationKind.PlanDowngradeCancel)
                && (o.Status == BillingOperationStatus.Pending || o.Status == BillingOperationStatus.Unknown && o.RequestedAt > since),
            cancellationToken);
        var may = canManage && open && pending is null && !moving;
        return new BillingCancellationDto(
            canManage,
            may && !subscription.CancelAtPeriodEnd,
            may && subscription.CancelAtPeriodEnd,
            subscription.CancelAtPeriodEnd ? subscription.CancellationChangedAt : null,
            pending?.Kind switch
            {
                BillingOperationKind.SubscriptionCancel => "Cancel",
                BillingOperationKind.SubscriptionResume => "Resume",
                _ => null,
            },
            pending?.Id);
    }

    public async Task<BillingOverdueDto?> OverdueAsync(
        Subscription? subscription, Guid workspaceId, CancellationToken cancellationToken)
    {
        if (subscription is not { Status: SubscriptionStatus.PastDue or SubscriptionStatus.Unpaid }) return null;

        var now = clock.UtcNow;
        var invoice = await db.Invoices.AsNoTracking()
            .Where(i => i.AccountId == subscription.AccountId && i.SubscriptionId == subscription.Id
                && i.Status == InvoiceStatus.Open && i.IssuedAt != null
                && (i.LastPaymentFailedAt != null || i.DueAt < now))
            .OrderByDescending(i => i.IssuedAt).ThenByDescending(i => i.Id)
            .FirstOrDefaultAsync(cancellationToken);
        BillingOverdueInvoiceDto? owed = null;
        if (invoice is not null)
        {
            var pending = (await payments.PendingAsync(
                subscription.AccountId, new Dictionary<Guid, DateTimeOffset?> { [invoice.Id] = invoice.LastPaymentFailedAt }, now, cancellationToken))
                .Contains(invoice.Id);
            owed = new BillingOverdueInvoiceDto(
                invoice.Id, invoice.Number, invoice.IssuedAt!.Value, invoice.DueAt, invoice.LastPaymentFailedAt,
                invoice.Amount.Amount, invoice.Amount.Currency, pending,
                !pending && await payments.CanPayAsync(workspaceId, cancellationToken));
        }

        var card = (await cards.ListAsync(subscription.AccountId, workspaceId, cancellationToken)).FirstOrDefault(c => c.IsDefault);
        return new BillingOverdueDto(
            subscription.PastDueSince,
            overdue.RestrictedFrom(subscription),
            overdue.RefusesNewSeats(subscription),
            owed,
            card is null ? null : new BillingOverdueCardDto(card.Brand, card.Last4, card.DeclinedAt is not null));
    }

    private async Task<bool> CanManageAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var snapshot = executionContext.Snapshot
            ?? throw new SecurityMisconfigurationException("Subscription authorization requires the request execution context.");
        if (snapshot.WorkspaceId != workspaceId)
            throw new SecurityMisconfigurationException("Subscription authorization must stay in the request workspace.");

        // Authorization descriptor only: the command is never dispatched here.
        var request = new CancelSubscriptionCommand(workspaceId, Guid.Empty, 0);
        var descriptor = descriptors.GetRequired(typeof(CancelSubscriptionCommand));
        var current = snapshot with { Resource = null };
        var facts = await factsProvider.ResolveAsync(descriptor, current, request, cancellationToken);
        return policy.Evaluate(descriptor, current, facts, request).Kind == AccessDecisionKind.Allowed;
    }
}
