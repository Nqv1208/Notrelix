using Notrelix.Application.Features.Billing.Provider;

namespace Notrelix.Application.Features.Billing.Subscriptions;

/// <summary>A subscription the provider bills for another number of members than the account has.</summary>
public sealed record SeatQuantityMismatch(
    Guid SubscriptionId, string ProviderSubscriptionId, int MemberSeats, string? ProviderScheduleId = null);

public interface IBillingSeatQuantityStore
{
    /// <summary>
    /// Open subscriptions billed by the provider whose last reported quantity is not the number of members of the account, in no
    /// fixed order, so one the provider keeps refusing never holds up the others.
    /// </summary>
    Task<IReadOnlyList<SeatQuantityMismatch>> ListMismatchedAsync(int take, CancellationToken cancellationToken);
}

/// <summary>
/// Keeps the number of members the provider bills equal to the members of the account, whoever joined or left and by whatever way.
/// Nothing is stored here: the subscription follows the event the provider then sends, and until it arrives a repeated pass finds
/// the provider already right. Each pass compares again, so a missed or failed change is made by the next one.
/// </summary>
public sealed class BillingSeatQuantityRunner(
    IBillingSeatQuantityStore store, IBillingSubscriptionProvider provider, ILogger<BillingSeatQuantityRunner> logger)
{
    /// <summary>Returns how many subscriptions the provider now bills for the right number of members.</summary>
    public async Task<int> RunOnceAsync(int batchSize, CancellationToken cancellationToken)
    {
        var settled = 0;
        foreach (var item in await store.ListMismatchedAsync(batchSize, cancellationToken))
        {
            var result = await provider.SetQuantityAsync(
                item.ProviderSubscriptionId, item.MemberSeats, cancellationToken, item.ProviderScheduleId);
            if (result.Succeeded)
            {
                settled++;
                continue;
            }

            logger.LogWarning(
                "The billed members of subscription {SubscriptionId} could not be changed ({ErrorCode})", item.SubscriptionId, result.ErrorCode);
            // The provider is away or not set up: the others would fail the same way, and each would wait for its timeout.
            if (result.Retryable || result.ErrorCode == BillingProviderErrors.NotConfigured) break;
        }

        return settled;
    }
}
