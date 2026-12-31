namespace Notrelix.Application.Features.Billing.Lifecycle;

/// <summary>What the worker did to one subscription.</summary>
public enum BillingLifecycleOutcome
{
    TrialEnded,
    Renewed,
    Expired,
    Canceled,

    /// <summary>The row is no longer due, or the worker's decision was None: nothing changed.</summary>
    Unchanged,
}

/// <summary>The store the lifecycle worker uses. Each call is its own unit of work under the background login.</summary>
public interface IBillingLifecycleStore
{
    /// <summary>
    /// Creates the Free subscription of up to <paramref name="take"/> active accounts that have no open account-level
    /// subscription. A second run, or another worker, creates nothing more. Returns how many were created.
    /// </summary>
    Task<int> EnsureDefaultSubscriptionsAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);

    /// <summary>Ids of platform-managed subscriptions whose period has ended and that the policy may act on.</summary>
    Task<IReadOnlyList<Guid>> ListDueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Applies the policy to one subscription: locks the row (a concurrent worker skips it), decides again from the locked
    /// row, and changes it. Returns null when another worker holds the row.
    /// </summary>
    Task<BillingLifecycleOutcome?> ApplyAsync(Guid subscriptionId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Marks up to <paramref name="take"/> manual overrides whose expiry has passed as Expired, publishing the fact.</summary>
    Task<int> ExpireOverridesAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);

    /// <summary>Provider calls still pending and provider events still unapplied that are older than <paramref name="before"/>.</summary>
    Task<(int Operations, int Events)> CountStuckAsync(DateTimeOffset before, CancellationToken cancellationToken);
}

public sealed record BillingLifecycleRunSummary(int Created, int TrialsEnded, int Renewed, int Expired, int Failed, int Canceled = 0)
{
    public int Total => Created + TrialsEnded + Renewed + Expired + Failed + Canceled;
}

/// <summary>
/// One pass of the subscription lifecycle: default Free subscriptions first, then each due subscription one at a time. A
/// failure on one subscription is logged by type only and never stops the rest of the batch. Every instant comes from the
/// clock, so a pass at a given time always decides the same way.
/// </summary>
public sealed class BillingLifecycleRunner(IBillingLifecycleStore store, IDateTimeProvider clock, ILogger<BillingLifecycleRunner> logger)
{
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(15);

    public async Task<BillingLifecycleRunSummary> RunOnceAsync(int batchSize, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var created = await store.EnsureDefaultSubscriptionsAsync(now, batchSize, cancellationToken);
        var overrides = await store.ExpireOverridesAsync(now, batchSize, cancellationToken);
        if (overrides > 0) logger.LogInformation("{Count} manual entitlement overrides expired", overrides);
        var stuck = await store.CountStuckAsync(now - StuckAfter, cancellationToken);
        // The signal an alert rule reads: nothing should wait this long while the workers run.
        if (stuck.Operations > 0 || stuck.Events > 0)
            logger.LogError(
                "Billing is behind: {Operations} provider calls and {Events} provider events have waited more than {Minutes} minutes",
                stuck.Operations, stuck.Events, StuckAfter.TotalMinutes);
        var ids = await store.ListDueAsync(now, batchSize, cancellationToken);
        var ended = 0; var renewed = 0; var expired = 0; var canceled = 0; var failed = 0;

        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                switch (await store.ApplyAsync(id, now, cancellationToken))
                {
                    case BillingLifecycleOutcome.TrialEnded: ended++; break;
                    case BillingLifecycleOutcome.Renewed: renewed++; break;
                    case BillingLifecycleOutcome.Expired: expired++; break;
                    case BillingLifecycleOutcome.Canceled: canceled++; break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError("Billing subscription {SubscriptionId} could not be advanced ({ExceptionType})", id, ex.GetType().Name);
                failed++;
            }
        }

        return new BillingLifecycleRunSummary(created, ended, renewed, expired, failed, canceled);
    }
}
