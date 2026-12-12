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

    /// <summary>
    /// The provider price of each purchasable plan family, by family key (for example <c>pro</c>). Not secret. A family without a
    /// price cannot be bought: the checkout fails closed as not mapped.
    /// </summary>
    public Dictionary<string, string> Prices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public override string ToString() => "Billing:Stripe (credentials redacted)";
}
