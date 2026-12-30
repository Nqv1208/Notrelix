using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Plans;

/// <summary>
/// Resolves the plan an account is on: the revision the newest Active, Trialing or PastDue account-level subscription
/// references while it is inside its period, otherwise the platform default plan. An overdue payment does not lower the plan: past
/// the grace it only stops new members and guests (<see cref="BillingOverdueReader"/>).
/// </summary>
public sealed class BillingPlanResolver
{
    private readonly IBillingDbContext _context;
    private readonly IDateTimeProvider _clock;
    private readonly BillingPlanCatalogReader _catalog;
    private readonly int _graceDays;

    /// <summary>Uses the default grace. The container injects the configured one.</summary>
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
        _graceDays = grace.Value.PastDueGraceDays;
    }

    public async Task<BillingPlanDefinition> ResolveAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // Untracked: a second read in the same request must see a plan changed meanwhile, not the instance already loaded.
        if (await ResolveSubscriptionAsync(accountId, track: false, cancellationToken) is { } subscription
            && await _catalog.FindByIdAsync(subscription.PlanId, cancellationToken) is { } subscribed)
            return subscribed;

        return await _catalog.GetDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// The account-level subscription the plan comes from: Active or Trialing inside its period, or PastDue inside its period or
    /// its grace, whichever is longer. Events cannot move the period of a PastDue subscription, so a term nobody pays ends; the
    /// grace counts too because the event with the new period can arrive after the failure and be out of order. Unpaid,
    /// Incomplete, Canceled and Expired subscriptions carry no paid plan.
    /// </summary>
    public Task<Subscription?> ResolveSubscriptionAsync(Guid accountId, CancellationToken cancellationToken) =>
        ResolveSubscriptionAsync(accountId, track: true, cancellationToken);

    private async Task<Subscription?> ResolveSubscriptionAsync(Guid accountId, bool track, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var subscriptions = track ? _context.Subscriptions : _context.Subscriptions.AsNoTracking();
        var candidates = await subscriptions
            .Where(s => s.AccountId == accountId
                && s.WorkspaceId == null
                && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.Trialing || s.Status == SubscriptionStatus.PastDue)
                && (s.CurrentPeriodEnd > now || s.Status == SubscriptionStatus.PastDue))
            .OrderByDescending(s => s.CreatedAt)
            .Take(1)
            .ToListAsync(cancellationToken);

        if (candidates.Count != 1) return null;
        var subscription = candidates[0];
        return subscription.CurrentPeriodEnd > now || subscription.PastDueGraceEnd(_graceDays) > now ? subscription : null;
    }
}

/// <summary>
/// How long after its first failed payment an account may still take in new members and guests. Bound from
/// <c>Billing:Plans:Grace</c>. The default is the recorded decision of 14 whole days; 0 stops new members at the first failure.
/// </summary>
public sealed class BillingPlanGraceOptions
{
    public const string SectionName = "Billing:Plans:Grace";

    public int PastDueGraceDays { get; init; } = 14;
}

public sealed class BillingPlanGraceOptionsValidator : IValidateOptions<BillingPlanGraceOptions>
{
    public ValidateOptionsResult Validate(string? name, BillingPlanGraceOptions options) =>
        options.PastDueGraceDays < 0 || options.PastDueGraceDays > 366
            ? ValidateOptionsResult.Fail($"{BillingPlanGraceOptions.SectionName}:PastDueGraceDays must be between 0 and 366.")
            : ValidateOptionsResult.Success;
}
