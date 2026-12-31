using Notrelix.Application.Features.Billing.Provider;

namespace Notrelix.Application.Features.Billing.Subscriptions;

/// <summary>A subscription of a closed account that the provider would still renew.</summary>
public sealed record RenewingClosedSubscription(Guid SubscriptionId, string ProviderSubscriptionId, string? ProviderScheduleId = null);

public interface IBillingAccountClosureStore
{
    /// <summary>Open provider subscriptions of closed accounts that do not end with their period yet, in no fixed order.</summary>
    Task<IReadOnlyList<RenewingClosedSubscription>> ListRenewingAsync(int take, CancellationToken cancellationToken);
}

/// <summary>
/// Stops the billing of closed accounts: asks the provider to end each of their subscriptions with its period. Nothing is stored
/// here; the subscription follows the event the provider then sends, and until it arrives a repeated pass asks again, which changes
/// nothing. Reopening the account takes nothing back: the Owner resumes the subscription from the billing page.
/// </summary>
public sealed class BillingAccountClosureRunner(
    IBillingAccountClosureStore store, IBillingSubscriptionProvider provider, ILogger<BillingAccountClosureRunner> logger)
{
    /// <summary>Returns how many subscriptions the provider now ends with their period.</summary>
    public async Task<int> RunOnceAsync(int batchSize, CancellationToken cancellationToken)
    {
        var stopped = 0;
        foreach (var item in await store.ListRenewingAsync(batchSize, cancellationToken))
        {
            // Setting the flag is the same however often it is asked, so each request has its own key: one key per closure would
            // answer from the provider's memory after the flag was taken back and change nothing.
            var result = await provider.SetCancelAtPeriodEndAsync(
                new SetProviderCancellation($"billing-account-closed:{Guid.NewGuid():D}", item.ProviderSubscriptionId, true, item.ProviderScheduleId),
                cancellationToken);
            if (result.Succeeded)
            {
                stopped++;
                continue;
            }

            logger.LogWarning(
                "Subscription {SubscriptionId} of a closed account could not be ended ({ErrorCode})", item.SubscriptionId, result.ErrorCode);
            // The provider is away or not set up: the others would fail the same way, and each would wait for its timeout.
            if (result.Retryable || result.ErrorCode == BillingProviderErrors.NotConfigured) break;
        }

        return stopped;
    }
}
