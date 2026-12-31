namespace Notrelix.Application.Features.Billing.Provider;

/// <summary>What the payment provider does with an invoice it issued: try a payment, and hand out its document.</summary>
public interface IBillingInvoiceProvider
{
    /// <summary>
    /// Asks the provider to charge an open invoice to the method on file, once per key. Success means the provider took the
    /// attempt, not that the invoice is paid: that is known only when the provider reports the settlement.
    /// </summary>
    Task<BillingProviderResult<ProviderInvoicePayment>> PayInvoiceAsync(
        PayProviderInvoice request, CancellationToken cancellationToken);

    /// <summary>What the invoice says now. Reads only: it is how an attempt with no known outcome is resolved.</summary>
    Task<BillingProviderResult<ProviderInvoiceState>> GetInvoiceStateAsync(
        string providerInvoiceId, CancellationToken cancellationToken);

    /// <summary>A fresh link to the document (PDF) the provider produced for an issued invoice.</summary>
    Task<BillingProviderResult<ProviderHostedSession>> GetInvoiceDocumentAsync(
        string providerInvoiceId, CancellationToken cancellationToken);
}

/// <summary>The provider's status of an invoice (<c>open</c>, <c>paid</c>, <c>void</c>, <c>uncollectible</c>).</summary>
public sealed record ProviderInvoiceState(string Status)
{
    public bool Paid => Status == "paid";
}

public sealed record PayProviderInvoice(string IdempotencyKey, string ProviderInvoiceId);

/// <summary>
/// An accepted attempt. <see cref="ActionUrl"/> is the provider's page of the invoice, present only when the bank wants the
/// person to confirm the payment there.
/// </summary>
public sealed record ProviderInvoicePayment(string? ActionUrl);
