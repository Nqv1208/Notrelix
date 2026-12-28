using Notrelix.Domain.Billing.BillingEvents;

namespace Notrelix.Application.Features.Billing.Webhooks;

/// <summary>The provider event types this system knows. Anything else is recorded as <see cref="BillingEventType.Unmapped"/>.</summary>
public static class BillingEventTypeMap
{
    public static BillingEventType? Map(string providerEventType) => providerEventType switch
    {
        "customer.subscription.created" => BillingEventType.SubscriptionCreated,
        "customer.subscription.updated" => BillingEventType.SubscriptionUpdated,
        "customer.subscription.deleted" => BillingEventType.SubscriptionDeleted,
        "invoice.paid" => BillingEventType.InvoicePaid,
        "invoice.payment_failed" => BillingEventType.InvoicePaymentFailed,
        "invoice.finalized" => BillingEventType.InvoiceFinalized,
        "invoice.voided" => BillingEventType.InvoiceVoided,
        "invoice.marked_uncollectible" => BillingEventType.InvoiceUncollectible,
        "payment_method.attached" or "payment_method.detached" or "payment_method.updated"
            or "payment_method.automatically_updated" or "customer.updated" => BillingEventType.PaymentMethodsChanged,
        _ => null,
    };
}
