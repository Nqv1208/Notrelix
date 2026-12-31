namespace Notrelix.Domain.Billing.Operations;

/// <summary>What a billing operation asks the payment provider for.</summary>
public enum BillingOperationKind
{
    /// <summary>A hosted checkout session to subscribe the account to a paid plan.</summary>
    Checkout,

    /// <summary>A hosted billing portal session to manage the subscription and payment details.</summary>
    Portal,

    /// <summary>One payment attempt of an open invoice with the method on file.</summary>
    InvoicePayment,

    /// <summary>A fresh link to the document of an issued invoice.</summary>
    InvoiceDocument,

    /// <summary>Ask the provider to end the subscription when its paid period ends.</summary>
    SubscriptionCancel,

    /// <summary>Ask the provider to take back a scheduled end, so the subscription renews.</summary>
    SubscriptionResume,

    /// <summary>Ask the provider to move the subscription to a lower paid plan when its period ends.</summary>
    PlanDowngrade,

    /// <summary>Ask the provider to take back that scheduled move.</summary>
    PlanDowngradeCancel
}
