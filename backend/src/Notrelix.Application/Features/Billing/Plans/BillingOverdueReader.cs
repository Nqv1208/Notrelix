using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Plans;

/// <summary>
/// The one place that decides what an overdue payment restricts: new members and guests, once the grace has run out, and nothing
/// else. The period does not matter: an account that still owes a term that ended does not get its seats back by waiting.
/// </summary>
public sealed class BillingOverdueReader(IBillingDbContext context, IDateTimeProvider clock, IOptions<BillingPlanGraceOptions> grace)
{
    /// <summary>When the account stops (or stopped) taking new members, or null while it owes nothing.</summary>
    public DateTimeOffset? RestrictedFrom(Subscription subscription) =>
        subscription.PastDueGraceEnd(grace.Value.PastDueGraceDays);

    public bool RefusesNewSeats(Subscription subscription) =>
        subscription.RefusesNewSeats(grace.Value.PastDueGraceDays, clock.UtcNow);

    public async Task<bool> RefusesNewSeatsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var owing = await context.Subscriptions
            .Where(s => s.AccountId == accountId
                && s.WorkspaceId == null
                && (s.Status == SubscriptionStatus.PastDue || s.Status == SubscriptionStatus.Unpaid))
            .ToListAsync(cancellationToken);
        return owing.Any(RefusesNewSeats);
    }
}
