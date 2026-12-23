using Notrelix.Application.Features.Billing.Abstractions;

namespace Notrelix.Application.Features.Billing.PaymentMethods;

/// <summary>
/// Tells the provider which card an account is charged on, after the local default changed and before that change commits. A
/// refusal throws, so the local change is rolled back and the two sides never disagree. An account the provider does not know
/// has nothing to tell.
/// </summary>
public sealed class ProviderDefaultPaymentMethod(
    IBillingCustomerStore customers, IPaymentMethodStore store, IPaymentMethodProvider provider)
{
    public async Task SetAsync(Guid accountId, string providerMethodId, CancellationToken cancellationToken)
    {
        if ((await customers.FindAsync(accountId, cancellationToken)).ProviderCustomerId is not { } customerId) return;

        var subscriptionId = await store.FindChargedSubscriptionAsync(accountId, cancellationToken);
        var made = await provider.SetDefaultAsync(
            new SetProviderDefaultMethod(customerId, subscriptionId, providerMethodId), cancellationToken);
        if (!made.Succeeded) throw PaymentMethodMapper.RollBack(made.ErrorCode!, made.Retryable);
    }
}
