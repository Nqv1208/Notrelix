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
    PaymentMethodsChanged,

    /// <summary>The provider issued an invoice: it has its number and can be paid.</summary>
    InvoiceFinalized,
    InvoiceVoided,

    /// <summary>The provider stopped collecting an invoice.</summary>
    InvoiceUncollectible
}
