using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Plans;

/// <summary>
/// Resolves the plan an account is on: the revision the newest Active, Trialing or PastDue account-level subscription
/// references while it is inside its period, otherwise the platform default plan.
/// </summary>
public sealed class BillingPlanResolver
{
    private readonly IBillingDbContext _context;
    private readonly IDateTimeProvider _clock;
    private readonly BillingPlanCatalogReader _catalog;
    private readonly TimeSpan _pastDueGrace;

    /// <summary>Uses the default grace (7 days). The container injects the configured one.</summary>
    public BillingPlanResolver(IBillingDbContext context, IDateTimeProvider clock, BillingPlanCatalogReader catalog)
        : this(context, clock, catalog, Options.Create(new BillingPlanGraceOptions()))
    {
    }

    public BillingPlanResolver(
        IBillingDbContext context, IDateTimeProvider clock, BillingPlanCatalogReader catalog, IOptions<BillingPlanGraceOptions> grace)
    {
        _context = context;
        _clock = clock;
        _catalog = catalog;
        _pastDueGrace = TimeSpan.FromDays(grace.Value.PastDueGraceDays);
    }

    public async Task<BillingPlanDefinition> ResolveAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (await ResolveSubscriptionAsync(accountId, cancellationToken) is { } subscription
            && await _catalog.FindByIdAsync(subscription.PlanId, cancellationToken) is { } subscribed)
            return subscribed;

        return await _catalog.GetDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// The account-level subscription the plan comes from. Active or Trialing inside its period, or PastDue while its grace lasts: a PastDue
    /// subscription keeps the paid plan only until <c>PastDueSince</c> plus the grace, and never beyond its period end (events
    /// cannot extend a PastDue period). Unpaid, Incomplete, Canceled and Expired subscriptions carry no paid plan.
    /// </summary>
    public async Task<Subscription?> ResolveSubscriptionAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var candidates = await _context.Subscriptions
            .Where(s => s.AccountId == accountId
                && s.WorkspaceId == null
                && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing || s.Status == SubscriptionStatus.PastDue)
                && s.CurrentPeriodEnd > now)
            .OrderByDescending(s => s.CreatedAt)
            .Take(1)
            .ToListAsync(cancellationToken);

        if (candidates.Count != 1) return null;
        var subscription = candidates[0];
        if (subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing) return subscription;

        // PastDue: only while the grace after the first failure has not run out. No recorded start means no paid plan.
        return subscription.PastDueSince is { } since && now < since + _pastDueGrace ? subscription : null;
    }
}

/// <summary>
/// How long a PastDue subscription keeps its paid plan after its first failed payment. Bound from <c>Billing:Plans:Grace</c>.
/// The length is an open owner question; the default is 7 days, and 0 removes the paid plan at the first failure.
/// </summary>
public sealed class BillingPlanGraceOptions
{
    public const string SectionName = "Billing:Plans:Grace";

    public int PastDueGraceDays { get; init; } = 7;
}

public sealed class BillingPlanGraceOptionsValidator : IValidateOptions<BillingPlanGraceOptions>
{
    public ValidateOptionsResult Validate(string? name, BillingPlanGraceOptions options) =>
        options.PastDueGraceDays < 0 || options.PastDueGraceDays > 366
            ? ValidateOptionsResult.Fail($"{BillingPlanGraceOptions.SectionName}:PastDueGraceDays must be between 0 and 366.")
            : ValidateOptionsResult.Success;
}
