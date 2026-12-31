using System.Text.Json;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Features.Billing.Events;

/// <summary>
/// The fields of a stored provider delivery that billing state needs. Read from the raw payload, which is kept as received:
/// nothing here is persisted, and no card or bank data is ever read. A field the payload does not carry is null.
/// </summary>
public sealed record ProviderEventFacts(
    string? CustomerId,
    string? SubscriptionId,
    string? ProviderStatus,
    (DateTimeOffset Start, DateTimeOffset End)? Period,
    bool? CancelAtPeriodEnd,
    string? PriceId = null,
    string? DefaultMethodId = null,
    ProviderInvoiceFacts? Invoice = null,
    int? Quantity = null,
    string? ScheduleId = null)
{
    /// <summary>
    /// Reads the facts of a delivery. The provider's current layout puts the period on the subscription item and the
    /// invoice's subscription under its parent; the older top-level fields are read when present.
    /// </summary>
    public static ProviderEventFacts Parse(string rawJson)
    {
        using var document = JsonDocument.Parse(rawJson);
        var root = document.RootElement;
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("object", out var obj) || obj.ValueKind != JsonValueKind.Object)
        {
            return new ProviderEventFacts(null, null, null, null, null);
        }

        var objectType = StringAt(obj, "object");
        // A customer is its own subject, and a card that was just detached names its customer only as the previous value.
        var customer = objectType == "customer"
            ? StringAt(obj, "id")
            : StringAt(obj, "customer")
                ?? (objectType == "payment_method" && data.TryGetProperty("previous_attributes", out var previous)
                    && previous.ValueKind == JsonValueKind.Object
                    ? StringAt(previous, "customer")
                    : null);
        var subscription = StringAt(obj, "subscription")
            ?? (obj.TryGetProperty("parent", out var parent) && parent.ValueKind == JsonValueKind.Object
                && parent.TryGetProperty("subscription_details", out var details) && details.ValueKind == JsonValueKind.Object
                ? StringAt(details, "subscription")
                : null);

        // A subscription object carries its own id; an invoice carries the subscription it belongs to.
        var subscriptionId = objectType == "subscription" ? StringAt(obj, "id") : subscription;

        var status = StringAt(obj, "status");
        var period = ReadPeriod(obj);

        return new ProviderEventFacts(customer, subscriptionId, status, period, ReadCancelAtPeriodEnd(obj, period),
            objectType == "subscription" ? ReadPriceId(obj) : null,
            objectType == "subscription" ? StringAt(obj, "default_payment_method") : null,
            objectType == "invoice" ? ProviderInvoiceFacts.Read(obj) : null,
            objectType == "subscription" ? ReadQuantity(obj) : null,
            objectType == "subscription" ? StringAt(obj, "schedule") : null);
    }

    /// <summary>Maps the provider's subscription status to the canonical one. Unknown values map to null.</summary>
    public static SubscriptionStatus? MapStatus(string? providerStatus) => providerStatus switch
    {
        "trialing" => SubscriptionStatus.Trialing,
        "active" => SubscriptionStatus.Active,
        "past_due" => SubscriptionStatus.PastDue,
        "canceled" => SubscriptionStatus.Canceled,
        "unpaid" => SubscriptionStatus.Unpaid,
        "incomplete" => SubscriptionStatus.Incomplete,
        "incomplete_expired" => SubscriptionStatus.Expired,
        _ => null,
    };

    /// <summary>The provider price of the subscription's first item. Only a subscription object carries its items.</summary>
    private static string? ReadPriceId(JsonElement obj) =>
        FirstItem(obj) is { } item && item.TryGetProperty("price", out var price) && price.ValueKind == JsonValueKind.Object
            ? StringAt(price, "id")
            : null;

    /// <summary>The number of members the provider bills on the subscription's first item.</summary>
    private static int? ReadQuantity(JsonElement obj) =>
        FirstItem(obj) is { } item && item.TryGetProperty("quantity", out var value) && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var quantity) && quantity > 0
            ? quantity
            : null;

    private static JsonElement? FirstItem(JsonElement obj) =>
        obj.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Object
        && items.TryGetProperty("data", out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0
        && list[0].ValueKind == JsonValueKind.Object
            ? list[0]
            : null;

    /// <summary>
    /// Whether the subscription ends with its current period. The provider says it with a flag, or (its own pages do, for newer
    /// subscriptions) with a cancel date: a date inside the period is the same end, a later one leaves this period renewing.
    /// </summary>
    private static bool? ReadCancelAtPeriodEnd(JsonElement obj, (DateTimeOffset Start, DateTimeOffset End)? period)
    {
        if (!obj.TryGetProperty("cancel_at_period_end", out var flag) || flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return null;
        return flag.GetBoolean() || UnixAt(obj, "cancel_at") is { } cancelAt && period is { } current && cancelAt <= current.End;
    }

    private static (DateTimeOffset, DateTimeOffset)? ReadPeriod(JsonElement obj)
    {
        var source = obj;
        if (!obj.TryGetProperty("current_period_start", out _) && !obj.TryGetProperty("current_period_end", out _))
        {
            if (FirstItem(obj) is not { } item) return null;
            source = item;
        }

        return UnixAt(source, "current_period_start") is { } start && UnixAt(source, "current_period_end") is { } end
            ? (start, end)
            : null;
    }

    internal static DateTimeOffset? UnixAt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var seconds)
        && seconds > 0 && seconds < 253402300800
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    internal static string? StringAt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() is { Length: > 0 } text ? text : null
            : null;
}
