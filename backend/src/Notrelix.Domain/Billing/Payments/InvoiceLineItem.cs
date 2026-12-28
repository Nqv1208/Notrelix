namespace Notrelix.Domain.Billing.Payments;

/// <summary>
/// One line of an issued invoice: what was charged, how many, at which price and for which period, copied when the invoice is
/// issued so it stays readable after a price change. Never changed afterwards.
/// </summary>
public class InvoiceLineItem : Entity
{
    public const int MaxDescriptionLength = 500;

    public Guid InvoiceId { get; private set; }
    public int Position { get; private set; }
    public string Description { get; private set; } = null!;

    /// <summary>Null when the provider reports none for the line (a flat charge or a credit).</summary>
    public decimal? Quantity { get; private set; }

    /// <summary>The price of one unit. Null when the provider reports none; it is never derived from the amount.</summary>
    public decimal? UnitAmount { get; private set; }

    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = null!;
    public DateTimeOffset? PeriodStart { get; private set; }
    public DateTimeOffset? PeriodEnd { get; private set; }

    private InvoiceLineItem() { }

    internal static InvoiceLineItem Record(Guid invoiceId, int position, IssuedInvoiceLine line, string currency)
    {
        Guard.NotEmpty(invoiceId);
        Guard.NotNull(line);
        Guard.NotNullOrWhiteSpace(line.Description);
        Guard.NotNullOrWhiteSpace(currency);

        var description = line.Description.Trim();
        return new InvoiceLineItem
        {
            InvoiceId = invoiceId,
            Position = position,
            Description = description.Length > MaxDescriptionLength ? description[..MaxDescriptionLength] : description,
            Quantity = line.Quantity,
            UnitAmount = line.UnitAmount,
            Amount = line.Amount,
            Currency = currency.ToUpperInvariant(),
            PeriodStart = line.PeriodStart,
            PeriodEnd = line.PeriodEnd
        };
    }
}
