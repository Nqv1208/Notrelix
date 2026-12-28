namespace Notrelix.Domain.Billing.Payments;

/// <summary>What a payment method needs its owner's attention for, most urgent first.</summary>
public enum PaymentMethodWarning
{
    None,

    /// <summary>The expiry month starts next month or sooner.</summary>
    ExpiringSoon,

    /// <summary>The expiry month is over.</summary>
    Expired,

    /// <summary>The last charge on the method failed.</summary>
    Declined
}

/// <summary>
/// The one rule that says when a card needs attention, shared by the page and the notice worker so they never disagree.
/// A card is valid through the end of its expiry month (UTC). The warning starts on the first day of the month before the
/// expiry month ("a card expiring next month"), and the card is expired from the first day of the month after it.
/// </summary>
public static class PaymentMethodWarnings
{
    public static PaymentMethodWarning Evaluate(int expiryMonth, int expiryYear, DateTimeOffset? declinedAt, DateTimeOffset now)
    {
        if (declinedAt is not null) return PaymentMethodWarning.Declined;
        if (expiryMonth is < 1 or > 12 || expiryYear is < 2000 or > 2200) return PaymentMethodWarning.None;

        var firstOfExpiryMonth = new DateTimeOffset(expiryYear, expiryMonth, 1, 0, 0, 0, TimeSpan.Zero);
        if (now >= firstOfExpiryMonth.AddMonths(1)) return PaymentMethodWarning.Expired;
        return now >= firstOfExpiryMonth.AddMonths(-1) ? PaymentMethodWarning.ExpiringSoon : PaymentMethodWarning.None;
    }

    /// <summary>The period a notice about <paramref name="warning"/> belongs to, so a repeat of the same one is not sent twice.</summary>
    public static string NoticeKey(PaymentMethodWarning warning, int expiryMonth, int expiryYear, DateTimeOffset? declinedAt) => warning switch
    {
        PaymentMethodWarning.ExpiringSoon => $"expiring:{expiryYear:D4}-{expiryMonth:D2}",
        PaymentMethodWarning.Expired => $"expired:{expiryYear:D4}-{expiryMonth:D2}",
        PaymentMethodWarning.Declined => $"declined:{declinedAt!.Value.UtcDateTime:yyyyMMddHHmmss}",
        _ => string.Empty,
    };
}
