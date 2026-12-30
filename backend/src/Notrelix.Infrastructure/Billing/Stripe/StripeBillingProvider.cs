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
    ILogger<StripeBillingProvider> logger) : IBillingProvider, IBillingInvoiceProvider, IBillingSubscriptionProvider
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

        var terms = await PostFormAsync(
            $"v1/subscriptions/{request.ProviderSubscriptionId}", request.IdempotencyKey, "a subscription change",
            [new("cancel_at_period_end", request.CancelAtPeriodEnd ? "true" : "false")],
            ReadTerms, cancellationToken);

        // A cancel date set on the provider's own page is another field: an answer that still ends the subscription is not a success.
        return terms.Succeeded && terms.Value!.CancelAtPeriodEnd != request.CancelAtPeriodEnd
            ? BillingProviderResult<ProviderSubscriptionTerms>.Failure(BillingProviderErrors.NotApplied, retryable: false)
            : terms;
    }

    public async Task<BillingProviderResult<ProviderSubscriptionQuantity>> SetQuantityAsync(
        string providerSubscriptionId, int quantity, CancellationToken cancellationToken)
    {
        if (!IsIdOf("sub_", providerSubscriptionId) || quantity < 1)
            return BillingProviderResult<ProviderSubscriptionQuantity>.Failure(BillingProviderErrors.Rejected, retryable: false);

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
