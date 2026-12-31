using Notrelix.Application.Features.Billing.InvoiceProfiles;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Infrastructure.Configuration;

namespace Notrelix.Infrastructure.Billing.Stripe;

/// <summary>
/// The Stripe adapter behind <see cref="IBillingProvider"/>, over plain HTTP (no SDK). The base address is fixed in code,
/// never taken from configuration or a request. Bodies are form-encoded, the API version is pinned, and every create carries
/// the caller's Idempotency-Key. Without a secret key no request leaves the process: the call fails closed as not configured.
/// Nothing logged names the key, a signature or a payload; only status codes and the failure class.
/// </summary>
internal sealed class StripeBillingProvider(
    IHttpClientFactory httpClients,
    IOptionsMonitor<StripeBillingOptions> options,
    IOptions<FrontendOptions> frontend,
    ILogger<StripeBillingProvider> logger)
    : IBillingProvider, IBillingInvoiceProvider, IBillingSubscriptionProvider, IBillingCustomerDetailsProvider,
    IBillingInvoiceCorrectionProvider
{
    public const string HttpClientName = "notrelix-billing-stripe";

    /// <summary>The pinned API version. Stripe does not allow downgrades; move it deliberately, with the response changes reviewed.</summary>
    public const string ApiVersion = "2026-11-18.endive";

    /// <summary>The payment waits for the person at their bank. It never leaves this adapter: the caller gets the page to open.</summary>
    private const string ActionRequired = "billing.provider.action-required";

    public static readonly Uri BaseAddress = new("https://api.stripe.com/");
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    public Task<BillingProviderResult<ProviderCustomer>> CreateCustomerAsync(
        CreateProviderCustomer request, CancellationToken cancellationToken) =>
        PostFormAsync(
            "v1/customers", request.IdempotencyKey, "a customer creation",
            [new KeyValuePair<string, string>("metadata[notrelix_account_id]", request.AccountId.ToString("D"))],
            root => root.TryGetProperty("id", out var id)
                    && id.ValueKind == JsonValueKind.String
                    && id.GetString() is { Length: > 0 } customerId
                    && customerId.StartsWith("cus_", StringComparison.Ordinal)
                    && customerId.Length <= 255
                ? new ProviderCustomer(customerId)
                : null,
            cancellationToken);

    public Task<BillingProviderResult<ProviderInvoiceState>> VoidInvoiceAsync(
        string idempotencyKey, string providerInvoiceId, CancellationToken cancellationToken) =>
        PostFormAsync(
            "v1/invoices/" + Uri.EscapeDataString(providerInvoiceId) + "/void", idempotencyKey, "an invoice void", [],
            root => root.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String
                    && status.GetString() == "void"
                ? new ProviderInvoiceState("void")
                : null,
            cancellationToken);

    public Task<BillingProviderResult<ProviderCreditNotes>> ListCreditNotesAsync(
        string providerInvoiceId, CancellationToken cancellationToken) =>
        GetAsync(
            "v1/credit_notes?limit=100&invoice=" + Uri.EscapeDataString(providerInvoiceId), "a credit note list",
            root =>
            {
                // shortcut: one page of 100; an invoice with more credit notes reads as malformed and is refused.
                if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array
                    || (root.TryGetProperty("has_more", out var more) && more.ValueKind == JsonValueKind.True))
                    return null;
                var notes = data.EnumerateArray().Select(ReadCreditNote).ToList();
                return notes.All(n => n is not null) ? new ProviderCreditNotes(notes!) : null;
            },
            cancellationToken);

    public Task<BillingProviderResult<ProviderCreditNote>> CreateCreditNoteAsync(
        CreateProviderCreditNote request, CancellationToken cancellationToken)
    {
        var amount = request.AmountMinor.ToString(CultureInfo.InvariantCulture);
        return PostFormAsync(
            "v1/credit_notes", request.IdempotencyKey, "a credit note",
            [
                new("invoice", request.ProviderInvoiceId),
                new("amount", amount),
                // A paid invoice needs to say where the money goes: to the customer's balance, never back to the card here.
                new("credit_amount", amount),
                new($"metadata[{BillingOperationTrace.MetadataKey}]", request.OperationId.ToString("D")),
            ],
            ReadCreditNote,
            cancellationToken);
    }

    private static ProviderCreditNote? ReadCreditNote(JsonElement note) =>
        note.ValueKind == JsonValueKind.Object
        && note.TryGetProperty("amount", out var amount) && amount.ValueKind == JsonValueKind.Number && amount.TryGetInt64(out var minor)
            ? new ProviderCreditNote(
                minor,
                note.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String && status.GetString() == "void",
                note.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object
                && metadata.TryGetProperty(BillingOperationTrace.MetadataKey, out var id) && Guid.TryParse(id.GetString(), out var operation)
                    ? operation
                    : null)
            : null;

    public Task<BillingProviderResult<ProviderCustomer>> UpdateCustomerDetailsAsync(
        UpdateProviderCustomerDetails request, CancellationToken cancellationToken)
    {
        var fields = request.Fields;
        List<KeyValuePair<string, string>> form =
        [
            new("name", fields.Company),
            new("email", fields.BillingEmail),
            new("address[line1]", fields.AddressLine),
            new("address[city]", fields.City),
            new("address[country]", fields.Country),
        ];
        // The tax id is printed as entered, as a custom field: it makes no claim about tax. An empty value removes the field.
        if (fields.TaxId is { } taxId)
        {
            form.Add(new("invoice_settings[custom_fields][0][name]", "Tax ID"));
            form.Add(new("invoice_settings[custom_fields][0][value]", taxId));
        }
        else
        {
            form.Add(new("invoice_settings[custom_fields]", ""));
        }

        return PostFormAsync(
            "v1/customers/" + Uri.EscapeDataString(request.ProviderCustomerId), request.IdempotencyKey, "a customer update", form,
            root => root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                    && id.GetString() == request.ProviderCustomerId
                ? new ProviderCustomer(request.ProviderCustomerId)
                : null,
            cancellationToken);
    }

    public Task<BillingProviderResult<ProviderHostedSession>> CreateCheckoutSessionAsync(
        CreateProviderCheckout request, CancellationToken cancellationToken)
    {
        if (!options.CurrentValue.Prices.TryGetValue(request.PlanFamily, out var priceId)
            || !priceId.StartsWith("price_", StringComparison.Ordinal))
            return Task.FromResult(BillingProviderResult<ProviderHostedSession>.Failure(BillingProviderErrors.PlanNotMapped, retryable: false));
        if (ReturnAddress(request.ReturnPath) is not { } returnUrl)
            return Task.FromResult(BillingProviderResult<ProviderHostedSession>.Failure(BillingProviderErrors.NotConfigured, retryable: false));

        var accountId = request.AccountId.ToString("D");
        var operationId = request.OperationId.ToString("D");
        return PostFormAsync(
            "v1/checkout/sessions", request.IdempotencyKey, "a checkout session",
            [
                new("mode", "subscription"),
                new("customer", request.ProviderCustomerId),
                new("line_items[0][price]", priceId),
                new("line_items[0][quantity]", request.Quantity.ToString(CultureInfo.InvariantCulture)),
                new("success_url", returnUrl + "?checkout=success"),
                new("cancel_url", returnUrl + "?checkout=canceled"),
                new("client_reference_id", accountId),
                new("subscription_data[metadata][notrelix_account_id]", accountId),
                new($"metadata[{BillingOperationTrace.MetadataKey}]", operationId),
                new($"subscription_data[metadata][{BillingOperationTrace.MetadataKey}]", operationId),
            ],
            ReadHostedUrl,
            cancellationToken);
    }

    public Task<BillingProviderResult<ProviderHostedSession>> CreatePortalSessionAsync(
        CreateProviderPortal request, CancellationToken cancellationToken)
    {
        if (ReturnAddress(request.ReturnPath) is not { } returnUrl)
            return Task.FromResult(BillingProviderResult<ProviderHostedSession>.Failure(BillingProviderErrors.NotConfigured, retryable: false));

        return PostFormAsync(
            "v1/billing_portal/sessions", request.IdempotencyKey, "a portal session",
            [
                new("customer", request.ProviderCustomerId),
                new("return_url", returnUrl),
            ],
            ReadHostedUrl,
            cancellationToken);
    }

    public async Task<BillingProviderResult<ProviderInvoicePayment>> PayInvoiceAsync(
        PayProviderInvoice request, CancellationToken cancellationToken)
    {
        if (!IsInvoiceId(request.ProviderInvoiceId))
            return BillingProviderResult<ProviderInvoicePayment>.Failure(BillingProviderErrors.Rejected, retryable: false);

        var paid = await PostFormAsync(
            $"v1/invoices/{request.ProviderInvoiceId}/pay", request.IdempotencyKey, "an invoice payment", [],
            root => IsObject(root, "invoice") ? new ProviderInvoicePayment(null) : null,
            cancellationToken);
        if (paid.ErrorCode != ActionRequired) return paid;

        // The bank wants the person: the provider's own page of the invoice is where the payment is finished.
        var page = await GetAsync(
            $"v1/invoices/{request.ProviderInvoiceId}", "an invoice page", root => ReadHostedUrl(root, "hosted_invoice_url"), cancellationToken);
        return page.Succeeded
            ? BillingProviderResult<ProviderInvoicePayment>.Success(new ProviderInvoicePayment(page.Value!.Url))
            : BillingProviderResult<ProviderInvoicePayment>.Failure(page.ErrorCode!, page.Retryable);
    }

    public Task<BillingProviderResult<ProviderInvoiceState>> GetInvoiceStateAsync(
        string providerInvoiceId, CancellationToken cancellationToken) =>
        IsInvoiceId(providerInvoiceId)
            ? GetAsync(
                $"v1/invoices/{providerInvoiceId}", "an invoice", root =>
                    IsObject(root, "invoice") && root.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.String
                        ? new ProviderInvoiceState(status.GetString()!)
                        : null,
                cancellationToken)
            : Task.FromResult(Refused<ProviderInvoiceState>(BillingProviderErrors.Rejected));

    public Task<BillingProviderResult<ProviderHostedSession>> GetInvoiceDocumentAsync(
        string providerInvoiceId, CancellationToken cancellationToken) =>
        IsInvoiceId(providerInvoiceId)
            ? GetAsync(
                $"v1/invoices/{providerInvoiceId}", "an invoice document", root => ReadHostedUrl(root, "invoice_pdf"), cancellationToken)
            : Task.FromResult(BillingProviderResult<ProviderHostedSession>.Failure(BillingProviderErrors.Rejected, retryable: false));

    public async Task<BillingProviderResult<ProviderSubscriptionTerms>> SetCancelAtPeriodEndAsync(
        SetProviderCancellation request, CancellationToken cancellationToken)
    {
        if (!IsIdOf("sub_", request.ProviderSubscriptionId))
            return BillingProviderResult<ProviderSubscriptionTerms>.Failure(BillingProviderErrors.Rejected, retryable: false);

        // The provider refuses the flag while a schedule holds the subscription, so the schedule (and its plan change) goes first.
        if (request.ProviderScheduleId is { } scheduleId)
        {
            var released = await ReleaseScheduleAsync(scheduleId, cancellationToken);
            if (!released.Succeeded) return BillingProviderResult<ProviderSubscriptionTerms>.Failure(released.ErrorCode!, released.Retryable);
        }

        var terms = await PostFormAsync(
            $"v1/subscriptions/{request.ProviderSubscriptionId}", request.IdempotencyKey, "a subscription change",
            [new("cancel_at_period_end", request.CancelAtPeriodEnd ? "true" : "false")],
            ReadTerms, cancellationToken);

        // A cancel date set on the provider's own page is another field: an answer that still ends the subscription is not a success.
        return terms.Succeeded && terms.Value!.CancelAtPeriodEnd != request.CancelAtPeriodEnd
            ? BillingProviderResult<ProviderSubscriptionTerms>.Failure(BillingProviderErrors.NotApplied, retryable: false)
            : terms;
    }

    public bool CanSell(string planFamily) => PriceOf(planFamily) is not null;

    private string? PriceOf(string planFamily) =>
        options.CurrentValue.Prices.TryGetValue(planFamily, out var price) && price.StartsWith("price_", StringComparison.Ordinal)
            ? price
            : null;

    /// <summary>
    /// A change at the period end is a subscription schedule, the provider's own mechanism for it: the first phase repeats the
    /// running period as it is, the second bills the new price from the boundary, and the schedule then releases the subscription.
    /// Nothing is prorated or charged before the boundary. An existing schedule is rewritten, so a later choice replaces an earlier one.
    /// </summary>
    public async Task<BillingProviderResult<ProviderScheduledChange>> SchedulePlanChangeAsync(
        SchedulePlanChange request, CancellationToken cancellationToken)
    {
        if (!IsIdOf("sub_", request.ProviderSubscriptionId))
            return Refused<ProviderScheduledChange>(BillingProviderErrors.Rejected);
        if (PriceOf(request.PlanFamily) is not { } price)
            return Refused<ProviderScheduledChange>(BillingProviderErrors.PlanNotMapped);

        var subscription = await GetAsync(
            $"v1/subscriptions/{request.ProviderSubscriptionId}", "a subscription", ReadScheduling, cancellationToken);
        if (!subscription.Succeeded)
            return BillingProviderResult<ProviderScheduledChange>.Failure(subscription.ErrorCode!, subscription.Retryable);
        // Ended with its period (possibly on the provider's own page): a schedule would bring it back.
        if (subscription.Value!.Ending) return Refused<ProviderScheduledChange>(BillingProviderErrors.NotApplied);

        var schedule = subscription.Value.ScheduleId is { } attached
            ? await GetAsync($"v1/subscription_schedules/{attached}", "a subscription schedule", ReadSchedule, cancellationToken)
            : await PostFormAsync(
                "v1/subscription_schedules", request.IdempotencyKey + ":schedule", "a new subscription schedule",
                [new("from_subscription", request.ProviderSubscriptionId)],
                ReadSchedule, cancellationToken);
        if (!schedule.Succeeded) return BillingProviderResult<ProviderScheduledChange>.Failure(schedule.ErrorCode!, schedule.Retryable);
        if (schedule.Value!.Current is not { } current)
            return Refused<ProviderScheduledChange>(BillingProviderErrors.NotApplied);

        var quantity = current.Quantity.ToString(CultureInfo.InvariantCulture);
        // shortcut: the catalog sells monthly periods only; send the plan's period when it sells another.
        // shortcut: phase settings the product never sets (discounts, tax rates) are not carried over; add them if it ever does.
        var held = await PostFormAsync(
            $"v1/subscription_schedules/{schedule.Value.Id}", $"{request.IdempotencyKey}:phases:{quantity}", "a scheduled plan change",
            [
                new("end_behavior", "release"),
                new("proration_behavior", "none"),
                new("phases[0][items][0][price]", current.PriceId),
                new("phases[0][items][0][quantity]", quantity),
                new("phases[0][start_date]", Unix(current.Start)),
                new("phases[0][end_date]", Unix(current.End)),
                new("phases[1][items][0][price]", price),
                new("phases[1][items][0][quantity]", quantity),
                new("phases[1][duration][interval]", "month"),
                new("phases[1][duration][interval_count]", "1"),
                new("phases[1][proration_behavior]", "none"),
            ],
            // Only an answer that holds the new price from the end of the running period is a success.
            root => ReadSchedule(root) is { } answer && answer.Next.Any(p => p.PriceId == price && p.Start == current.End)
                ? new ProviderScheduledChange(answer.Id, DateTimeOffset.FromUnixTimeSeconds(current.End))
                : null,
            cancellationToken);
        // A schedule made here and then refused would only block later changes of the subscription.
        if (!held.Succeeded && !held.Retryable && subscription.Value.ScheduleId is null)
            await ReleaseScheduleAsync(schedule.Value.Id, cancellationToken);
        return held;
    }

    public async Task<BillingProviderResult<ProviderScheduleReleased>> ReleaseScheduleAsync(
        string providerScheduleId, CancellationToken cancellationToken)
    {
        if (!IsIdOf("sub_sched_", providerScheduleId)) return Refused<ProviderScheduleReleased>(BillingProviderErrors.Rejected);

        var released = await PostFormAsync(
            $"v1/subscription_schedules/{providerScheduleId}/release", Guid.NewGuid().ToString("D"), "a schedule release", [],
            root => IsObject(root, "subscription_schedule") ? new ProviderScheduleReleased(providerScheduleId) : null,
            cancellationToken);
        if (released.ErrorCode != BillingProviderErrors.Rejected) return released;

        // Releasing twice is refused: a schedule that is over already is what was asked for.
        var schedule = await GetAsync(
            $"v1/subscription_schedules/{providerScheduleId}", "a subscription schedule", ReadSchedule, cancellationToken);
        return schedule is { Succeeded: true, Value.Over: true }
            ? BillingProviderResult<ProviderScheduleReleased>.Success(new ProviderScheduleReleased(providerScheduleId))
            : released;
    }

    /// <summary>
    /// The member number of a subscription a schedule holds. A change made on the subscription alone would be undone at the next
    /// phase, so every current and coming phase gets it; a schedule with no coming change is released instead. Null when the
    /// subscription is to be changed directly.
    /// </summary>
    private async Task<BillingProviderResult<ProviderSubscriptionQuantity>?> SetScheduledQuantityAsync(
        string providerScheduleId, int quantity, CancellationToken cancellationToken)
    {
        if (!IsIdOf("sub_sched_", providerScheduleId)) return Refused<ProviderSubscriptionQuantity>(BillingProviderErrors.Rejected);
        var schedule = await GetAsync(
            $"v1/subscription_schedules/{providerScheduleId}", "a subscription schedule", ReadSchedule, cancellationToken);
        if (!schedule.Succeeded) return BillingProviderResult<ProviderSubscriptionQuantity>.Failure(schedule.ErrorCode!, schedule.Retryable);
        if (schedule.Value!.Over) return null;
        if (schedule.Value.Current is not { } current || schedule.Value.Next.Count == 0)
        {
            var released = await ReleaseScheduleAsync(providerScheduleId, cancellationToken);
            return released.Succeeded
                ? null
                : BillingProviderResult<ProviderSubscriptionQuantity>.Failure(released.ErrorCode!, released.Retryable);
        }

        var number = quantity.ToString(CultureInfo.InvariantCulture);
        List<KeyValuePair<string, string>> form =
        [
            new("end_behavior", "release"),
            new("proration_behavior", "create_prorations"),
            new("phases[0][items][0][price]", current.PriceId),
            new("phases[0][items][0][quantity]", number),
            new("phases[0][start_date]", Unix(current.Start)),
            new("phases[0][end_date]", Unix(current.End)),
        ];
        for (var i = 0; i < schedule.Value.Next.Count; i++)
        {
            var phase = schedule.Value.Next[i];
            var at = $"phases[{(i + 1).ToString(CultureInfo.InvariantCulture)}]";
            form.Add(new($"{at}[items][0][price]", phase.PriceId));
            form.Add(new($"{at}[items][0][quantity]", number));
            form.Add(new($"{at}[end_date]", Unix(phase.End)));
            form.Add(new($"{at}[proration_behavior]", "none"));
        }

        return await PostFormAsync(
            $"v1/subscription_schedules/{providerScheduleId}", Guid.NewGuid().ToString("D"), "a scheduled member quantity", form,
            root => ReadSchedule(root)?.Current is { } held && held.Quantity == quantity ? new ProviderSubscriptionQuantity(quantity) : null,
            cancellationToken);
    }

    private sealed record SchedulingFacts(string? ScheduleId, bool Ending);

    private static SchedulingFacts? ReadScheduling(JsonElement root) =>
        ReadTerms(root) is { } terms
            ? new SchedulingFacts(
                root.TryGetProperty("schedule", out var schedule) && schedule.ValueKind == JsonValueKind.String
                && IsIdOf("sub_sched_", schedule.GetString()!)
                    ? schedule.GetString()
                    : null,
                terms.CancelAtPeriodEnd)
            : null;

    private sealed record Phase(long Start, long End, string PriceId, int Quantity);

    private sealed record Schedule(string Id, bool Over, Phase? Current, IReadOnlyList<Phase> Next);

    /// <summary>A schedule with its running phase and the ones after it; past phases are left out.</summary>
    private static Schedule? ReadSchedule(JsonElement root)
    {
        if (!IsObject(root, "subscription_schedule")
            || !root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String || !IsIdOf("sub_sched_", id.GetString()!)
            || !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
            return null;
        if (status.GetString() is "released" or "completed" or "canceled")
            return new Schedule(id.GetString()!, true, null, []);

        if (!root.TryGetProperty("phases", out var list) || list.ValueKind != JsonValueKind.Array
            || !root.TryGetProperty("current_phase", out var now) || now.ValueKind != JsonValueKind.Object
            || ReadNumber(now, "start_date") is not { } start)
            return null;

        Phase? current = null;
        var next = new List<Phase>();
        foreach (var item in list.EnumerateArray())
        {
            if (ReadPhase(item) is not { } phase) return null;
            if (phase.Start == start) current = phase;
            else if (phase.Start > start) next.Add(phase);
        }

        return current is null ? null : new Schedule(id.GetString()!, false, current, next);
    }

    private static Phase? ReadPhase(JsonElement phase) =>
        phase.ValueKind == JsonValueKind.Object
        && ReadNumber(phase, "start_date") is { } start && ReadNumber(phase, "end_date") is { } end
        && phase.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array && items.GetArrayLength() == 1
        && items[0].ValueKind == JsonValueKind.Object
        && items[0].TryGetProperty("price", out var price) && price.ValueKind == JsonValueKind.String
        && IsIdOf("price_", price.GetString()!)
        && ReadQuantity(items[0]) is { } quantity
            ? new Phase(start, end, price.GetString()!, quantity)
            : null;

    private static long? ReadNumber(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number
            : null;

    private static string Unix(long seconds) => seconds.ToString(CultureInfo.InvariantCulture);

    private static BillingProviderResult<T> Refused<T>(string code) => BillingProviderResult<T>.Failure(code, retryable: false);

    public async Task<BillingProviderResult<ProviderSubscriptionQuantity>> SetQuantityAsync(
        string providerSubscriptionId, int quantity, CancellationToken cancellationToken, string? providerScheduleId = null)
    {
        if (!IsIdOf("sub_", providerSubscriptionId) || quantity < 1)
            return BillingProviderResult<ProviderSubscriptionQuantity>.Failure(BillingProviderErrors.Rejected, retryable: false);
        if (providerScheduleId is not null
            && await SetScheduledQuantityAsync(providerScheduleId, quantity, cancellationToken) is { } scheduled)
            return scheduled;

        var item = await GetAsync($"v1/subscriptions/{providerSubscriptionId}", "a subscription", ReadOnlyItem, cancellationToken);
        if (!item.Succeeded) return BillingProviderResult<ProviderSubscriptionQuantity>.Failure(item.ErrorCode!, item.Retryable);
        if (item.Value!.Quantity == quantity)
            return BillingProviderResult<ProviderSubscriptionQuantity>.Success(new ProviderSubscriptionQuantity(quantity));

        // Setting a number is the same however often it is asked, so each request has its own key: a key per number would answer a
        // return to an earlier number from the provider's memory and change nothing.
        return await PostFormAsync(
            $"v1/subscription_items/{item.Value.Id}", Guid.NewGuid().ToString("D"), "a member quantity",
            [
                new("quantity", quantity.ToString(CultureInfo.InvariantCulture)),
                new("proration_behavior", "create_prorations"),
            ],
            root => IsObject(root, "subscription_item") && ReadQuantity(root) is { } billed ? new ProviderSubscriptionQuantity(billed) : null,
            cancellationToken);
    }

    public async Task<BillingProviderResult<ProviderSubscriptions>> ListSubscriptionsAsync(
        string providerCustomerId, CancellationToken cancellationToken)
    {
        if (!IsIdOf("cus_", providerCustomerId))
            return BillingProviderResult<ProviderSubscriptions>.Failure(BillingProviderErrors.Rejected, retryable: false);
        // shortcut: one page of 100, follow has_more if one customer ever holds more subscriptions than that
        return await GetAsync(
            $"v1/subscriptions?customer={providerCustomerId}&status=all&limit=100", "a subscription list",
            root => root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                ? new ProviderSubscriptions([.. data.EnumerateArray().Select(s => s.GetRawText())])
                : null,
            cancellationToken);
    }

    private sealed record SubscriptionItemLine(string Id, int Quantity);

    /// <summary>The one line of the subscription. With several, none is known to be the members, so nothing is changed.</summary>
    private static SubscriptionItemLine? ReadOnlyItem(JsonElement root) =>
        IsObject(root, "subscription")
        && root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Object
        && items.TryGetProperty("data", out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() == 1
        && list[0].ValueKind == JsonValueKind.Object
        && list[0].TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && IsIdOf("si_", id.GetString()!)
        && ReadQuantity(list[0]) is { } quantity
            ? new SubscriptionItemLine(id.GetString()!, quantity)
            : null;

    private static int? ReadQuantity(JsonElement item) =>
        item.TryGetProperty("quantity", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var quantity)
            ? quantity
            : null;

    private static ProviderSubscriptionTerms? ReadTerms(JsonElement root) =>
        IsObject(root, "subscription")
        && root.TryGetProperty("cancel_at_period_end", out var flag) && flag.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? new ProviderSubscriptionTerms(
                flag.GetBoolean() || root.TryGetProperty("cancel_at", out var at) && at.ValueKind == JsonValueKind.Number)
            : null;

    private static bool IsInvoiceId(string id) => IsIdOf("in_", id);

    /// <summary>The id goes into the request path, so nothing but the provider's own id shape is let through.</summary>
    private static bool IsIdOf(string prefix, string id) =>
        id.Length > prefix.Length && id.Length <= 255 && id.StartsWith(prefix, StringComparison.Ordinal)
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static bool IsObject(JsonElement root, string type) =>
        root.TryGetProperty("object", out var name) && name.ValueKind == JsonValueKind.String && name.GetString() == type;

    /// <summary>The application address a hosted page returns to: the configured app base plus a path the application chose.</summary>
    private string? ReturnAddress(string returnPath) =>
        frontend.AppBaseUrlOrNull() is { } baseUrl && returnPath.StartsWith('/') ? baseUrl + returnPath : null;

    /// <summary>
    /// The hosted page address from a provider answer. Only an https address on the provider's own domain is accepted: a link
    /// that leads anywhere else is never handed to a person.
    /// </summary>
    private static ProviderHostedSession? ReadHostedUrl(JsonElement root) => ReadHostedUrl(root, "url");

    private static ProviderHostedSession? ReadHostedUrl(JsonElement root, string field)
    {
        if (root.TryGetProperty(field, out var url)
            && url.ValueKind == JsonValueKind.String
            && url.GetString() is { Length: > 0 and <= 2048 } value
            && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.Host.EndsWith(".stripe.com", StringComparison.OrdinalIgnoreCase))
        {
            return new ProviderHostedSession(value);
        }

        return null;
    }

    private Task<BillingProviderResult<T>> PostFormAsync<T>(
        string path, string idempotencyKey, string what, List<KeyValuePair<string, string>> form,
        Func<JsonElement, T?> read, CancellationToken cancellationToken) where T : class
    {
        var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(form) };
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        return SendAsync(message, what, read, cancellationToken);
    }

    private Task<BillingProviderResult<T>> GetAsync<T>(
        string path, string what, Func<JsonElement, T?> read, CancellationToken cancellationToken) where T : class =>
        SendAsync(new HttpRequestMessage(HttpMethod.Get, path), what, read, cancellationToken);

    private async Task<BillingProviderResult<T>> SendAsync<T>(
        HttpRequestMessage request, string what, Func<JsonElement, T?> read, CancellationToken cancellationToken) where T : class
    {
        using var message = request;
        var secretKey = options.CurrentValue.SecretKey;
        if (string.IsNullOrWhiteSpace(secretKey))
            return BillingProviderResult<T>.Failure(BillingProviderErrors.NotConfigured, retryable: false);

        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secretKey);
        message.Headers.Add("Stripe-Version", ApiVersion);

        try
        {
            using var response = await httpClients.CreateClient(HttpClientName).SendAsync(message, cancellationToken);
            // The key carries the operation id, so a search for it finds the provider's own request id.
            logger.LogInformation(
                "The payment provider answered {StatusCode} to {What} (request {ProviderRequestId}, key {IdempotencyKey})",
                (int)response.StatusCode, what, HeaderOf(response.Headers, "Request-Id"), HeaderOf(message.Headers, "Idempotency-Key"));
            return await ReadAsync(response, what, read, cancellationToken);
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("The payment provider could not be reached for {What}", what);
            return BillingProviderResult<T>.Failure(BillingProviderErrors.Unavailable, retryable: true);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The payment provider did not answer in time for {What}", what);
            return BillingProviderResult<T>.Failure(BillingProviderErrors.Unavailable, retryable: true);
        }
    }

    private async Task<BillingProviderResult<T>> ReadAsync<T>(
        HttpResponseMessage response, string what, Func<JsonElement, T?> read, CancellationToken cancellationToken) where T : class
    {
        var status = (int)response.StatusCode;
        if (response.StatusCode == HttpStatusCode.Conflict)
            return BillingProviderResult<T>.Failure(BillingProviderErrors.Busy, retryable: true);
        if (status == 429 || status >= 500)
        {
            logger.LogWarning("The payment provider answered {StatusCode} to {What}", status, what);
            return BillingProviderResult<T>.Failure(BillingProviderErrors.Unavailable, retryable: true);
        }

        if (response.StatusCode == HttpStatusCode.PaymentRequired)
        {
            var code = await LogRefusalAsync(logger, response, what, cancellationToken);
            return BillingProviderResult<T>.Failure(
                code is "authentication_required" or "invoice_payment_intent_requires_action" or "payment_intent_action_required"
                    ? ActionRequired
                    : BillingProviderErrors.Declined,
                retryable: false);
        }

        if (!response.IsSuccessStatusCode)
        {
            await LogRefusalAsync(logger, response, what, cancellationToken);
            return BillingProviderResult<T>.Failure(BillingProviderErrors.Rejected, retryable: false);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(body);
            if (read(document.RootElement) is { } value)
                return BillingProviderResult<T>.Success(value);
        }
        catch (JsonException)
        {
            // Handled below with the same failure as a body without the expected field.
        }

        logger.LogWarning("The payment provider answered {What} without the expected result", what);
        return BillingProviderResult<T>.Failure(BillingProviderErrors.Malformed, retryable: false);
    }

    private static string? HeaderOf(HttpHeaders headers, string name) =>
        headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    /// <summary>
    /// Logs why a call was refused and returns the provider's error code. Only the fields that name the fault are read
    /// (type, code, param): the message and the body may name the person or the card, so they never reach a log.
    /// </summary>
    internal static async Task<string?> LogRefusalAsync(
        ILogger logger, HttpResponseMessage response, string what, CancellationToken cancellationToken)
    {
        string? type = null, code = null, param = null;
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
                (type, code, param) = (Field(error, "type"), Field(error, "code"), Field(error, "param"));
        }
        catch (JsonException)
        {
            // A body that is not the provider's error shape: the status and the request id still say which call it was.
        }

        logger.LogWarning(
            "The payment provider refused {What} with status {StatusCode}: type {ErrorType}, code {ErrorCode}, param {ErrorParam} (request {ProviderRequestId}, key {IdempotencyKey})",
            what, (int)response.StatusCode, type, code, param,
            HeaderOf(response.Headers, "Request-Id"), response.RequestMessage is { } sent ? HeaderOf(sent.Headers, "Idempotency-Key") : null);
        return code;

        static string? Field(JsonElement error, string name) =>
            error.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
