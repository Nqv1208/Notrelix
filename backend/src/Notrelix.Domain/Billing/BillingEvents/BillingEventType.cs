namespace Notrelix.Domain.Billing.BillingEvents;

public enum BillingEventType
{
    SubscriptionCreated,
    SubscriptionUpdated,
    SubscriptionDeleted,
    InvoicePaid,
    InvoicePaymentFailed,

    /// <summary>A provider event this system has no mapping for. It is kept as a receipt and ignored.</summary>
    Unmapped,

    /// <summary>Something about the cards the provider keeps for a customer changed: one was added, updated or removed, or the default moved.</summary>
    PaymentMethodsChanged
}
