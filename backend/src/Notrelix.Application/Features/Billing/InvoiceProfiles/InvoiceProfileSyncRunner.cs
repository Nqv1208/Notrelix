using Notrelix.Application.Features.Billing.Provider;

namespace Notrelix.Application.Features.Billing.InvoiceProfiles;

/// <summary>Details saved here that the provider customer of the account does not carry yet.</summary>
public sealed record UnsentInvoiceProfile(Guid AccountId, string ProviderCustomerId, InvoiceProfileFields Fields, long Version);

public interface IInvoiceProfileSyncStore
{
    /// <summary>Accounts with a provider customer and an unsent version, in no fixed order so a refused one holds up no other.</summary>
    Task<IReadOnlyList<UnsentInvoiceProfile>> ListUnsentAsync(int take, CancellationToken cancellationToken);

    Task<UnsentInvoiceProfile?> FindUnsentAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Records that the provider carries this version. When the details changed meanwhile, nothing counts as sent, because this
    /// call may have reached the provider after a newer one.
    /// </summary>
    Task MarkSentAsync(Guid accountId, long version, CancellationToken cancellationToken);
}

/// <summary>Replaces the whole set of buyer details of a provider customer; invoices issued afterwards carry them.</summary>
public interface IBillingCustomerDetailsProvider
{
    Task<BillingProviderResult<ProviderCustomer>> UpdateCustomerDetailsAsync(
        UpdateProviderCustomerDetails request, CancellationToken cancellationToken);
}

public sealed record UpdateProviderCustomerDetails(string IdempotencyKey, string ProviderCustomerId, InvoiceProfileFields Fields);

public sealed class InvoiceProfileSyncRunner(
    IInvoiceProfileSyncStore store, IBillingCustomerDetailsProvider provider, ILogger<InvoiceProfileSyncRunner> logger)
{
    public async Task<int> RunOnceAsync(int batchSize, CancellationToken cancellationToken)
    {
        var sent = 0;
        foreach (var profile in await store.ListUnsentAsync(batchSize, cancellationToken))
        {
            var result = await SendAsync(profile, cancellationToken);
            if (result.Succeeded)
            {
                sent++;
                continue;
            }

            if (result.Retryable || result.ErrorCode == BillingProviderErrors.NotConfigured) break;
        }

        return sent;
    }

    /// <summary>Before a purchase, so its first invoice carries the details. Null when nothing was left to send.</summary>
    public async Task<BillingProviderResult<ProviderCustomer>?> SendForAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        await store.FindUnsentAsync(accountId, cancellationToken) is { } profile
            ? await SendAsync(profile, cancellationToken)
            : null;

    private async Task<BillingProviderResult<ProviderCustomer>> SendAsync(
        UnsentInvoiceProfile profile, CancellationToken cancellationToken)
    {
        // A fresh key each time: the call only sets values, and the same version may have to be sent again.
        var result = await provider.UpdateCustomerDetailsAsync(
            new UpdateProviderCustomerDetails(
                $"notrelix-invoice-profile-{profile.AccountId:D}-{Guid.NewGuid():N}", profile.ProviderCustomerId, profile.Fields),
            cancellationToken);
        if (result.Succeeded) await store.MarkSentAsync(profile.AccountId, profile.Version, cancellationToken);
        else logger.LogWarning(
            "The invoice details of customer {ProviderCustomerId} could not be sent ({ErrorCode})", profile.ProviderCustomerId, result.ErrorCode);
        return result;
    }
}
