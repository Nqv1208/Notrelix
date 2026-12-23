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
    InvoiceDocument
}
