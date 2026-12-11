namespace Notrelix.Infrastructure.Billing.Stripe;

/// <summary>
/// The Stripe credentials, read from <c>Billing:Stripe</c>. Both are secrets: no default, never logged. An absent value is not
/// an error at startup: the adapter reports the provider as not configured and every call fails closed.
/// </summary>
public sealed class StripeBillingOptions
{
    public const string SectionName = "Billing:Stripe";

    /// <summary>The secret API key (server side only).</summary>
    public string? SecretKey { get; set; }

    /// <summary>The endpoint's signing secret, used to verify webhook deliveries.</summary>
    public string? WebhookSecret { get; set; }

    public override string ToString() => "Billing:Stripe (credentials redacted)";
}
