using System.Globalization;
using System.Text.Json;
using Notrelix.Domain.Billing.BillingEvents;
using Notrelix.Domain.Billing.Payments;

namespace Notrelix.Application.Features.Billing.Events;

/// <summary>
/// The invoice a provider delivery carries. Every invoice event holds the whole invoice as it stood, so any of them is enough to
/// record it. Present only when the delivery names an issued invoice with its number, currency and amounts. Amounts are read in
/// the provider's smallest unit and converted once here; tax is copied as reported and never computed. The buyer's address and
/// e-mail are not read: the document the provider hosts has them.
/// </summary>
public sealed record ProviderInvoiceFacts(
    IssuedInvoiceFacts Issued, InvoiceStatus? Status, int PaymentAttempts, DateTimeOffset? PaidAt)
{
    private const int MaxNumberLength = 100;
    private const int MaxBuyerNameLength = 200;
    private const int MaxTaxIdLength = 64;

    /// <summary>
    /// The state this event reports. A settling event states it by its type; a finalized or failed one by the invoice it carries.
    /// Null when the invoice is still a draft or in a state Billing does not know.
    /// </summary>
    public InvoiceStatus? StatusFor(BillingEventType type) => type switch
    {
        BillingEventType.InvoicePaid => InvoiceStatus.Paid,
        BillingEventType.InvoiceVoided => InvoiceStatus.Void,
        BillingEventType.InvoiceUncollectible => InvoiceStatus.Uncollectible,
        BillingEventType.InvoiceFinalized or BillingEventType.InvoicePaymentFailed when Status is not InvoiceStatus.Draft => Status,
        _ => null,
    };

    public InvoiceProgress? ProgressFor(BillingEventType type, DateTimeOffset providerCreatedAt, string providerEventId) =>
        StatusFor(type) is { } status
            ? new InvoiceProgress(
                status, PaymentAttempts, type == BillingEventType.InvoicePaymentFailed, PaidAt, providerCreatedAt, providerEventId)
            : null;

    internal static ProviderInvoiceFacts? Read(JsonElement invoice)
    {
        if (ProviderEventFacts.StringAt(invoice, "id") is not { Length: <= 255 } id
            || ProviderEventFacts.StringAt(invoice, "number") is not { Length: <= MaxNumberLength } number
            || ProviderEventFacts.StringAt(invoice, "currency") is not { Length: 3 } currency
            || IntegerAt(invoice, "total") is not { } total
            || (IntegerAt(invoice, "subtotal_excluding_tax") ?? IntegerAt(invoice, "subtotal")) is not { } subtotal)
        {
            return null;
        }

        var issuedAt = TransitionAt(invoice, "finalized_at") ?? ProviderEventFacts.UnixAt(invoice, "created");
        if (issuedAt is null) return null;

        var unit = new CurrencyUnit(currency);
        var lines = ReadLines(invoice, unit, out var truncated);
        var issued = new IssuedInvoiceFacts(
            id,
            number,
            Money.Create(unit.ToMajor(total), currency),
            IntegerAt(invoice, "amount_due") is { } due ? unit.ToMajor(due) : null,
            unit.ToMajor(subtotal),
            SumOf(invoice, "total_discount_amounts") is { } discount and not 0 ? unit.ToMajor(discount) : null,
            (SumOf(invoice, "total_taxes") ?? IntegerAt(invoice, "tax")) is { } tax ? unit.ToMajor(tax) : null,
            issuedAt.Value,
            ProviderEventFacts.UnixAt(invoice, "due_date"),
            Cut(ProviderEventFacts.StringAt(invoice, "customer_name"), MaxBuyerNameLength),
            Cut(FirstTaxId(invoice), MaxTaxIdLength),
            lines,
            truncated);

        return new ProviderInvoiceFacts(
            issued,
            MapStatus(ProviderEventFacts.StringAt(invoice, "status")),
            IntegerAt(invoice, "attempt_count") is { } attempts and >= 0 and <= int.MaxValue ? (int)attempts : 0,
            TransitionAt(invoice, "paid_at"));
    }

    private static InvoiceStatus? MapStatus(string? providerStatus) => providerStatus switch
    {
        "draft" => InvoiceStatus.Draft,
        "open" => InvoiceStatus.Open,
        "paid" => InvoiceStatus.Paid,
        "uncollectible" => InvoiceStatus.Uncollectible,
        "void" => InvoiceStatus.Void,
        _ => null,
    };

    private static List<IssuedInvoiceLine> ReadLines(JsonElement invoice, CurrencyUnit unit, out bool truncated)
    {
        truncated = false;
        var lines = new List<IssuedInvoiceLine>();
        if (!invoice.TryGetProperty("lines", out var list) || list.ValueKind != JsonValueKind.Object) return lines;
        truncated = list.TryGetProperty("has_more", out var more) && more.ValueKind == JsonValueKind.True;
        if (!list.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return lines;

        foreach (var line in data.EnumerateArray())
        {
            if (line.ValueKind != JsonValueKind.Object || IntegerAt(line, "amount") is not { } amount)
            {
                // A line that cannot be read is not dropped in silence: the reader is told the list is not whole.
                truncated = true;
                continue;
            }

            var period = line.TryGetProperty("period", out var value) && value.ValueKind == JsonValueKind.Object ? value : default;
            lines.Add(new IssuedInvoiceLine(
                ProviderEventFacts.StringAt(line, "description")?.Trim() is { Length: > 0 } text ? text : "-",
                IntegerAt(line, "quantity"),
                UnitAmount(line) is { } price ? unit.ToMajor(price) : null,
                unit.ToMajor(amount),
                period.ValueKind == JsonValueKind.Object ? ProviderEventFacts.UnixAt(period, "start") : null,
                period.ValueKind == JsonValueKind.Object ? ProviderEventFacts.UnixAt(period, "end") : null));
        }

        return lines;
    }

    /// <summary>The unit price in the smallest unit, which may have decimals. The current layout has it under pricing, the older one under price.</summary>
    private static decimal? UnitAmount(JsonElement line)
    {
        foreach (var holder in new[] { "pricing", "price" })
        {
            if (line.TryGetProperty(holder, out var pricing) && pricing.ValueKind == JsonValueKind.Object
                && ProviderEventFacts.StringAt(pricing, "unit_amount_decimal") is { } text
                && decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var amount))
            {
                return amount;
            }
        }

        return null;
    }

    /// <summary>The sum of the amounts of a list, or null when the provider sent none: no tax reported is not a tax of zero.</summary>
    private static long? SumOf(JsonElement invoice, string name)
    {
        if (!invoice.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0) return null;
        long sum = 0;
        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || IntegerAt(entry, "amount") is not { } amount) return null;
            sum = checked(sum + amount);
        }

        return sum;
    }

    private static string? FirstTaxId(JsonElement invoice) =>
        invoice.TryGetProperty("customer_tax_ids", out var ids) && ids.ValueKind == JsonValueKind.Array && ids.GetArrayLength() > 0
        && ids[0].ValueKind == JsonValueKind.Object
            ? ProviderEventFacts.StringAt(ids[0], "value")
            : null;

    private static DateTimeOffset? TransitionAt(JsonElement invoice, string name) =>
        invoice.TryGetProperty("status_transitions", out var transitions) && transitions.ValueKind == JsonValueKind.Object
            ? ProviderEventFacts.UnixAt(transitions, name)
            : null;

    private static long? IntegerAt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number
            : null;

    private static string? Cut(string? text, int max) => text is null || text.Length <= max ? text : text[..max];

    /// <summary>
    /// How the provider writes an amount of a currency: in cents for most, whole for the ones without a minor unit (the dong is
    /// one), in thousandths for a few.
    /// </summary>
    private readonly struct CurrencyUnit(string currency)
    {
        private readonly decimal _divisor = currency.ToUpperInvariant() switch
        {
            "BIF" or "CLP" or "DJF" or "GNF" or "JPY" or "KMF" or "KRW" or "MGA" or "PYG" or "RWF" or "VND" or "VUV" or "XAF"
                or "XOF" or "XPF" => 1m,
            "BHD" or "JOD" or "KWD" or "OMR" or "TND" => 1000m,
            _ => 100m,
        };

        public decimal ToMajor(decimal minor) => minor / _divisor;
    }
}
