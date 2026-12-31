using System.Text.Json.Nodes;
using Notrelix.Application.Features.Billing.Events;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Subscriptions;
using JsonValue = Notrelix.Domain.SharedKernel.JsonValue;

namespace Notrelix.Application.Features.Billing.Subscriptions;

/// <summary>What the account's open subscription says now, next to the provider customer the account pays as.</summary>
public sealed record ReconciliationCandidate(
    Guid AccountId,
    string ProviderCustomerId,
    Guid SubscriptionId,
    string? ProviderSubscriptionId,
    SubscriptionStatus Status,
    bool CancelAtPeriodEnd,
    DateTimeOffset CurrentPeriodStart,
    DateTimeOffset CurrentPeriodEnd,
    int? BilledQuantity,
    string? PlanFamily,
    DateTimeOffset? LastAppliedProviderCreatedAt,
    string? ProviderScheduleId = null,
    bool HasScheduledPlan = false);

public interface IBillingReconciliationStore
{
    /// <summary>Open account subscriptions of accounts that have a provider customer, ordered by account, after the given one.</summary>
    Task<IReadOnlyList<ReconciliationCandidate>> ListAsync(Guid afterAccountId, int take, CancellationToken cancellationToken);

    /// <summary>The plan family a provider price sells; null for a price that is not mapped.</summary>
    string? FamilyOfPrice(string priceId);

    /// <summary>Stores the receipt, unless an event of the same subscription still waits to be applied. True when it was stored.</summary>
    Task<bool> RecordAsync(BillingEvent receipt, CancellationToken cancellationToken);
}

/// <summary>
/// Finds what a lost provider event left behind. It reads each paying account's subscriptions from the provider and, when the
/// account's row says something else, stores that state as a subscription event. The event worker then applies it by the same
/// rules as a delivered one (order, closed status table, plan from price, audit), so nothing here writes a subscription.
/// Invoices are not compared.
/// </summary>
public sealed class BillingReconciliationRunner(
    IBillingReconciliationStore store,
    IBillingSubscriptionProvider provider,
    IDateTimeProvider clock,
    ILogger<BillingReconciliationRunner> logger)
{
    /// <summary>
    /// The read is dated this far back, so an event the provider creates around the read is not taken for older than it,
    /// whatever the two clocks say.
    /// </summary>
    private static readonly TimeSpan ClockMargin = TimeSpan.FromMinutes(1);

    /// <summary>Walks every paying account once. Returns how many differences were recorded.</summary>
    public async Task<int> RunOnceAsync(int batchSize, CancellationToken cancellationToken)
    {
        var recorded = 0;
        var after = Guid.Empty;
        while (true)
        {
            var page = await store.ListAsync(after, batchSize, cancellationToken);
            foreach (var row in page)
            {
                after = row.AccountId;
                // A row an event just moved is left for the next pass: that event is newer than this read would be dated.
                if (row.LastAppliedProviderCreatedAt > clock.UtcNow - ClockMargin - ClockMargin) continue;

                var answer = await provider.ListSubscriptionsAsync(row.ProviderCustomerId, cancellationToken);
                if (!answer.Succeeded)
                {
                    logger.LogWarning(
                        "Subscription {SubscriptionId} could not be read from the provider ({ErrorCode})", row.SubscriptionId, answer.ErrorCode);
                    // The provider is away or not set up: the others would fail the same way.
                    if (answer.Retryable || answer.ErrorCode == BillingProviderErrors.NotConfigured) return recorded;
                    continue;
                }

                if (Difference(row, answer.Value!.Objects) is { } receipt && await store.RecordAsync(receipt, cancellationToken))
                    recorded++;
                else if (SpentSchedule(row, answer.Value.Objects) is { } schedule)
                {
                    // The change it held took effect: while it stays attached, the provider's own billing page cannot change the plan.
                    var released = await provider.ReleaseScheduleAsync(schedule, cancellationToken);
                    if (!released.Succeeded)
                        logger.LogWarning(
                            "The spent schedule of subscription {SubscriptionId} could not be released ({ErrorCode})",
                            row.SubscriptionId, released.ErrorCode);
                }
            }

            if (page.Count < batchSize) return recorded;
        }
    }

    /// <summary>The schedule this system created, still attached at the provider although no change is waited for.</summary>
    private static string? SpentSchedule(ReconciliationCandidate row, IReadOnlyList<string> objects) =>
        !row.HasScheduledPlan && row.ProviderScheduleId is { } schedule
        && objects.Select(FactsOf).Any(f => f.SubscriptionId == row.ProviderSubscriptionId && f.ScheduleId == schedule)
            ? schedule
            : null;

    /// <summary>The event that would bring the row to the provider's state; null when the two already agree.</summary>
    private BillingEvent? Difference(ReconciliationCandidate row, IReadOnlyList<string> objects)
    {
        var read = objects.Select(json => (Json: json, Facts: FactsOf(json))).ToList();
        if (row.ProviderSubscriptionId is null)
        {
            // Never linked: the checkout's events were lost. Only one paid subscription can be taken for this account.
            read = read.Where(s => ProviderEventFacts.MapStatus(s.Facts.ProviderStatus)
                is SubscriptionStatus.Active or SubscriptionStatus.Trialing or SubscriptionStatus.PastDue).ToList();
            if (read.Count > 1)
            {
                logger.LogWarning(
                    "Account {AccountId} has {Count} running subscriptions at the provider and none is linked; none was taken",
                    row.AccountId, read.Count);
                return null;
            }
        }
        else
        {
            read = read.Where(s => s.Facts.SubscriptionId == row.ProviderSubscriptionId).ToList();
        }

        if (read.Count == 0)
        {
            if (row.ProviderSubscriptionId is not null)
                logger.LogWarning("The provider does not list the subscription of {SubscriptionId}", row.SubscriptionId);
            return null;
        }

        var (subscription, facts) = read[0];
        if (ProviderEventFacts.MapStatus(facts.ProviderStatus) is not { } status || facts.SubscriptionId is not { } providerId)
        {
            logger.LogWarning("The provider's state of subscription {SubscriptionId} could not be read", row.SubscriptionId);
            return null;
        }

        var differs = new List<string>();
        if (row.ProviderSubscriptionId is null) differs.Add("link");
        if (status != row.Status) differs.Add($"status {row.Status} to {status}");
        if (status is not (SubscriptionStatus.Canceled or SubscriptionStatus.Expired))
        {
            if (row.HasScheduledPlan && facts.ScheduleId is null) differs.Add("schedule");
            if (facts.CancelAtPeriodEnd is { } cancel && cancel != row.CancelAtPeriodEnd) differs.Add("cancellation");
            // A past due row keeps its period, whatever the provider says.
            if (status != SubscriptionStatus.PastDue && facts.Period is { } period
                && (period.Start != row.CurrentPeriodStart || period.End != row.CurrentPeriodEnd))
                differs.Add("period");
            if (facts.Quantity is { } quantity && quantity != row.BilledQuantity) differs.Add("members");
            if (status is SubscriptionStatus.Active or SubscriptionStatus.Trialing && facts.PriceId is { } price
                && store.FamilyOfPrice(price) is { } family && family != row.PlanFamily)
                differs.Add("plan");
        }

        if (differs.Count == 0) return null;
        logger.LogWarning(
            "Subscription {SubscriptionId} differs from the provider: {Differences}", row.SubscriptionId, string.Join(", ", differs));

        var now = clock.UtcNow;
        var at = DateTimeOffset.FromUnixTimeSeconds((now - ClockMargin).ToUnixTimeSeconds());
        var eventId = $"reconcile_{providerId}_{now.ToUnixTimeSeconds()}";
        var (type, name) = status == SubscriptionStatus.Canceled
            ? (BillingEventType.SubscriptionDeleted, "customer.subscription.deleted")
            : (BillingEventType.SubscriptionUpdated, "customer.subscription.updated");
        var envelope = new JsonObject
        {
            ["id"] = eventId,
            ["type"] = name,
            ["created"] = at.ToUnixTimeSeconds(),
            ["data"] = new JsonObject { ["object"] = JsonNode.Parse(subscription) },
        };
        return BillingEvent.Record(eventId, name, type, JsonValue.Create(envelope.ToJsonString()), at, providerId, now);
    }

    private static ProviderEventFacts FactsOf(string subscription) =>
        ProviderEventFacts.Parse(new JsonObject { ["data"] = new JsonObject { ["object"] = JsonNode.Parse(subscription) } }.ToJsonString());
}
