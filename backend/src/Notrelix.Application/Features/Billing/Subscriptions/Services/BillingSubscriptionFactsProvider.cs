using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Public.Subscription;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Subscriptions.Services;

/// <summary>
/// Producer-owned implementation of the Billing subscription surface.
/// An account satisfies the requirement while it has a current active or trialing subscription. Its tier decides nothing.
/// </summary>
public sealed class BillingSubscriptionFactsProvider : IBillingSubscriptionFacts
{
    private readonly IBillingDbContext _context;
    private readonly IDateTimeProvider _clock;

    public BillingSubscriptionFactsProvider(IBillingDbContext context, IDateTimeProvider clock)
    {
        _context = context;
        _clock = clock;
    }

    public Task<bool> SatisfiesRequirementAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        return _context.Subscriptions.AnyAsync(
            s => s.AccountId == accountId
                && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing)
                && s.CurrentPeriodEnd > now,
            cancellationToken);
    }
}
