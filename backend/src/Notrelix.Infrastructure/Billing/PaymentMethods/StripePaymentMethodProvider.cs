using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Infrastructure.Billing.Stripe;
using Notrelix.Infrastructure.Configuration;

namespace Notrelix.Infrastructure.Billing.PaymentMethods;

/// <summary>
/// The Stripe adapter behind <see cref="IPaymentMethodProvider"/>, over the same pinned HTTP client and credentials as
/// <see cref="StripeBillingProvider"/>. A card is entered on Stripe's hosted page (Checkout in setup mode), so no card data
/// reaches this process: the answers read here carry the payment method's id, brand, last four digits and expiry only, and only
/// those are returned. Ids that go into a request path are checked against the provider's shape first. Without a secret key no
/// request leaves the process. Nothing logged names a secret key, a provider object id or a payload; a refusal logs its error type, code and param.
/// </summary>
internal sealed partial class StripePaymentMethodProvider(
    IHttpClientFactory httpClients,
    IOptionsMonitor<StripeBillingOptions> options,
    IOptions<FrontendOptions> frontend,
    ILogger<StripePaymentMethodProvider> logger) : IPaymentMethodProvider
{
    [GeneratedRegex("^cs_(test|live)_[A-Za-z0-9]{1,200}$")]
    private static partial Regex SessionIdPattern();

    [GeneratedRegex("^pm_[A-Za-z0-9_]{1,250}$")]
    private static partial Regex MethodIdPattern();

    [GeneratedRegex("^cus_[A-Za-z0-9_]{1,250}$")]
    private static partial Regex CustomerIdPattern();

    [GeneratedRegex("^sub_[A-Za-z0-9_]{1,250}$")]
    private static partial Regex SubscriptionIdPattern();

    public Task<BillingProviderResult<ProviderSetupSession>> CreateSetupSessionAsync(
        CreateProviderSetupSession request, CancellationToken cancellationToken)
    {
        if (!CustomerIdPattern().IsMatch(request.ProviderCustomerId))
            return Task.FromResult(Failure<ProviderSetupSession>(BillingProviderErrors.Rejected));
        if (!request.ReturnPath.StartsWith('/') || frontend.AppBaseUrlOrNull() is not { } baseUrl)
            return Task.FromResult(Failure<ProviderSetupSession>(BillingProviderErrors.NotConfigured));

        var returnUrl = baseUrl + request.ReturnPath;
        return SendAsync(
            HttpMethod.Post, "v1/checkout/sessions", request.IdempotencyKey, "a card setup",
            [
                new("mode", "setup"),
                new("customer", request.ProviderCustomerId),
                new("allowed_payment_method_types[0]", "card"),
                new("success_url", returnUrl + "?payment-method=success&setup={CHECKOUT_SESSION_ID}"),
                new("cancel_url", returnUrl + "?payment-method=canceled"),
                new("metadata[notrelix_account_id]", request.AccountId.ToString("D")),
            ],
            ReadHostedUrl,
            notFoundIsFailure: true,
            cancellationToken);
    }

    public Task<BillingProviderResult<ProviderSetupOutcome>> ReadSetupAsync(string setupSessionId, CancellationToken cancellationToken)
    {
        if (!SessionIdPattern().IsMatch(setupSessionId))
            return Task.FromResult(Failure<ProviderSetupOutcome>(BillingProviderErrors.Rejected));

        // A session the provider does not know is a setup that never completed for anyone: the outcome says so.
        return SendAsync(
            HttpMethod.Get,
            $"v1/checkout/sessions/{setupSessionId}?expand[]=setup_intent.payment_method",
            idempotencyKey: null, "a card setup read", form: null,
            ReadSetup,
            notFoundIsFailure: false,
            cancellationToken,
            onNotFound: () => new ProviderSetupOutcome(null, false, null));
    }

    private sealed record MethodReference(string? Id);

    public async Task<BillingProviderResult<ProviderCards>> ReadCardsAsync(
        string providerCustomerId, string? providerSubscriptionId, CancellationToken cancellationToken)
    {
        if (!CustomerIdPattern().IsMatch(providerCustomerId)
            || (providerSubscriptionId is { } id && !SubscriptionIdPattern().IsMatch(id)))
            return Failure<ProviderCards>(BillingProviderErrors.Rejected);

        var cards = await SendAsync(
            HttpMethod.Get, $"v1/customers/{providerCustomerId}/payment_methods?type=card&limit=100", idempotencyKey: null,
            "a card list read", form: null, ReadCardList, notFoundIsFailure: true, cancellationToken);
        if (!cards.Succeeded) return Failure<ProviderCards>(cards.ErrorCode!, cards.Retryable);

        if (providerSubscriptionId is not null)
        {
            var charged = await SendAsync(
                HttpMethod.Get, $"v1/subscriptions/{providerSubscriptionId}", idempotencyKey: null, "a subscription card read",
                form: null, root => new MethodReference(StringAt(root, "default_payment_method")), notFoundIsFailure: true, cancellationToken);
            if (!charged.Succeeded) return Failure<ProviderCards>(charged.ErrorCode!, charged.Retryable);
            if (charged.Value!.Id is { } own)
                return BillingProviderResult<ProviderCards>.Success(new ProviderCards(cards.Value!, own));
        }

        var customer = await SendAsync(
            HttpMethod.Get, $"v1/customers/{providerCustomerId}", idempotencyKey: null, "a default card read", form: null,
            root => new MethodReference(
                root.TryGetProperty("invoice_settings", out var settings) && settings.ValueKind == JsonValueKind.Object
                    ? StringAt(settings, "default_payment_method")
                    : null),
            notFoundIsFailure: true, cancellationToken);
        return customer.Succeeded
            ? BillingProviderResult<ProviderCards>.Success(new ProviderCards(cards.Value!, customer.Value!.Id))
            : Failure<ProviderCards>(customer.ErrorCode!, customer.Retryable);
    }

    public async Task<BillingProviderResult<ProviderDone>> SetDefaultAsync(SetProviderDefaultMethod request, CancellationToken cancellationToken)
    {
        if (!CustomerIdPattern().IsMatch(request.ProviderCustomerId) || !MethodIdPattern().IsMatch(request.MethodId)
            || (request.ProviderSubscriptionId is { } id && !SubscriptionIdPattern().IsMatch(id)))
            return Failure<ProviderDone>(BillingProviderErrors.Rejected);

        // The subscription first: its own card is the one that is charged. Both calls set a value, so a repeat changes nothing.
        if (request.ProviderSubscriptionId is { } subscriptionId)
        {
            var charged = await SendAsync(
                HttpMethod.Post, $"v1/subscriptions/{subscriptionId}", idempotencyKey: null, "a subscription card change",
                [new("default_payment_method", request.MethodId)],
                _ => ProviderDone.Instance,
                notFoundIsFailure: true,
                cancellationToken);
            if (!charged.Succeeded) return charged;
        }

        return await SendAsync(
            HttpMethod.Post, $"v1/customers/{request.ProviderCustomerId}", idempotencyKey: null, "a default card change",
            [new("invoice_settings[default_payment_method]", request.MethodId)],
            _ => ProviderDone.Instance,
            notFoundIsFailure: true,
            cancellationToken);
    }

    public Task<BillingProviderResult<ProviderDone>> DetachAsync(string methodId, CancellationToken cancellationToken)
    {
        if (!MethodIdPattern().IsMatch(methodId))
            return Task.FromResult(Failure<ProviderDone>(BillingProviderErrors.Rejected));

        // A method the provider no longer has, or one that is no longer attached, is already detached.
        return SendAsync(
            HttpMethod.Post, $"v1/payment_methods/{methodId}/detach", idempotencyKey: null, "a card removal",
            form: [],
            _ => ProviderDone.Instance,
            notFoundIsFailure: false,
            cancellationToken,
            onNotFound: () => ProviderDone.Instance,
            badRequestMeansDone: true);
    }

    private static ProviderSetupSession? ReadHostedUrl(JsonElement root)
    {
        // Only an https address on the provider's own domain is accepted: a link that leads anywhere else is never handed on.
        if (root.TryGetProperty("url", out var url)
            && url.ValueKind == JsonValueKind.String
            && url.GetString() is { Length: > 0 and <= 2048 } value
            && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.Host.EndsWith(".stripe.com", StringComparison.OrdinalIgnoreCase))
        {
            return new ProviderSetupSession(value);
        }

        return null;
    }

    private static ProviderSetupOutcome? ReadSetup(JsonElement root)
    {
        var customer = StringAt(root, "customer");
        var complete = StringAt(root, "mode") == "setup" && StringAt(root, "status") == "complete";
        if (!complete
            || !root.TryGetProperty("setup_intent", out var intent) || intent.ValueKind != JsonValueKind.Object
            || StringAt(intent, "status") != "succeeded"
            || !intent.TryGetProperty("payment_method", out var method) || method.ValueKind != JsonValueKind.Object
            || StringAt(method, "type") != "card")
        {
            return new ProviderSetupOutcome(customer, false, null);
        }

        return ReadCard(method) is { } card ? new ProviderSetupOutcome(customer, true, card) : null;
    }

    /// <summary>
    /// Reads one page of cards. A list with a second page is not read at all: a partial list would make the cards that are
    /// missing from it look removed.
    /// </summary>
    private static List<ProviderCard>? ReadCardList(JsonElement root)
    {
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array
            || (root.TryGetProperty("has_more", out var more) && more.ValueKind == JsonValueKind.True))
            return null;

        var cards = new List<ProviderCard>(data.GetArrayLength());
        foreach (var method in data.EnumerateArray())
        {
            if (method.ValueKind != JsonValueKind.Object || ReadCard(method) is not { } card) return null;
            cards.Add(card);
        }

        return cards;
    }

    /// <summary>Reads the reference and the safe facts of a payment method that is a card; null when one of them is missing.</summary>
    private static ProviderCard? ReadCard(JsonElement method)
    {
        if (!method.TryGetProperty("card", out var card) || card.ValueKind != JsonValueKind.Object) return null;

        var id = StringAt(method, "id");
        var brand = StringAt(card, "brand");
        var last4 = StringAt(card, "last4");
        if (id is null || !MethodIdPattern().IsMatch(id) || brand is null || last4 is null
            || !card.TryGetProperty("exp_month", out var month) || !month.TryGetInt32(out var expMonth)
            || !card.TryGetProperty("exp_year", out var year) || !year.TryGetInt32(out var expYear))
        {
            return null;
        }

        return new ProviderCard(id, brand, last4, expMonth, expYear);
    }

    private static string? StringAt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() is { Length: > 0 } text ? text : null
            : null;

    private static BillingProviderResult<T> Failure<T>(string code, bool retryable = false) =>
        BillingProviderResult<T>.Failure(code, retryable);

    private async Task<BillingProviderResult<T>> SendAsync<T>(
        HttpMethod method, string path, string? idempotencyKey, string what, List<KeyValuePair<string, string>>? form,
        Func<JsonElement, T?> read, bool notFoundIsFailure, CancellationToken cancellationToken,
        Func<T>? onNotFound = null, bool badRequestMeansDone = false) where T : class
    {
        var secretKey = options.CurrentValue.SecretKey;
        if (string.IsNullOrWhiteSpace(secretKey)) return Failure<T>(BillingProviderErrors.NotConfigured);

        using var message = new HttpRequestMessage(method, path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secretKey);
        message.Headers.Add("Stripe-Version", StripeBillingProvider.ApiVersion);
        if (idempotencyKey is not null) message.Headers.Add("Idempotency-Key", idempotencyKey);
        if (form is not null) message.Content = new FormUrlEncodedContent(form);

        try
        {
            using var response = await httpClients.CreateClient(StripeBillingProvider.HttpClientName).SendAsync(message, cancellationToken);
            var status = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.Conflict) return Failure<T>(BillingProviderErrors.Busy, retryable: true);
            if (status == 429 || status >= 500)
            {
                logger.LogWarning("The payment provider answered {StatusCode} to {What}", status, what);
                return Failure<T>(BillingProviderErrors.Unavailable, retryable: true);
            }

            if (response.StatusCode == HttpStatusCode.NotFound && !notFoundIsFailure && onNotFound is not null)
                return BillingProviderResult<T>.Success(onNotFound());
            if (response.StatusCode == HttpStatusCode.BadRequest && badRequestMeansDone && onNotFound is not null
                && (await response.Content.ReadAsStringAsync(cancellationToken)).Contains("not attached", StringComparison.OrdinalIgnoreCase))
                return BillingProviderResult<T>.Success(onNotFound());

            if (!response.IsSuccessStatusCode)
            {
                await StripeBillingProvider.LogRefusalAsync(logger, response, what, cancellationToken);
                return Failure<T>(BillingProviderErrors.Rejected);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            try
            {
                using var document = JsonDocument.Parse(body);
                if (read(document.RootElement) is { } value) return BillingProviderResult<T>.Success(value);
            }
            catch (JsonException)
            {
                // Handled below with the same failure as a body without the expected fields.
            }

            logger.LogWarning("The payment provider answered {What} in a shape that was not expected", what);
            return Failure<T>(BillingProviderErrors.Malformed);
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("The payment provider could not be reached for {What}", what);
            return Failure<T>(BillingProviderErrors.Unavailable, retryable: true);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The payment provider did not answer in time for {What}", what);
            return Failure<T>(BillingProviderErrors.Unavailable, retryable: true);
        }
    }
}
