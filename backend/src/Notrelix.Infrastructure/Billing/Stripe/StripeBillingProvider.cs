using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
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
    ILogger<StripeBillingProvider> logger) : IBillingProvider
{
    public const string HttpClientName = "notrelix-billing-stripe";

    /// <summary>The pinned API version. Stripe does not allow downgrades; move it deliberately, with the response changes reviewed.</summary>
    public const string ApiVersion = "2026-11-18.endive";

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
        return PostFormAsync(
            "v1/checkout/sessions", request.IdempotencyKey, "a checkout session",
            [
                new("mode", "subscription"),
                new("customer", request.ProviderCustomerId),
                new("line_items[0][price]", priceId),
                new("line_items[0][quantity]", "1"),
                new("success_url", returnUrl + "?checkout=success"),
                new("cancel_url", returnUrl + "?checkout=canceled"),
                new("client_reference_id", accountId),
                new("subscription_data[metadata][notrelix_account_id]", accountId),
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

    /// <summary>The application address a hosted page returns to: the configured app base plus a path the application chose.</summary>
    private string? ReturnAddress(string returnPath) =>
        frontend.AppBaseUrlOrNull() is { } baseUrl && returnPath.StartsWith('/') ? baseUrl + returnPath : null;

    /// <summary>
    /// The hosted page address from a provider answer. Only an https address on the provider's own domain is accepted: a link
    /// that leads anywhere else is never handed to a person.
    /// </summary>
    private static ProviderHostedSession? ReadHostedUrl(JsonElement root)
    {
        if (root.TryGetProperty("url", out var url)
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

    private async Task<BillingProviderResult<T>> PostFormAsync<T>(
        string path, string idempotencyKey, string what, List<KeyValuePair<string, string>> form,
        Func<JsonElement, T?> read, CancellationToken cancellationToken) where T : class
    {
        var secretKey = options.CurrentValue.SecretKey;
        if (string.IsNullOrWhiteSpace(secretKey))
            return BillingProviderResult<T>.Failure(BillingProviderErrors.NotConfigured, retryable: false);

        using var message = new HttpRequestMessage(HttpMethod.Post, path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secretKey);
        message.Headers.Add("Stripe-Version", ApiVersion);
        message.Headers.Add("Idempotency-Key", idempotencyKey);
        message.Content = new FormUrlEncodedContent(form);

        try
        {
            using var response = await httpClients.CreateClient(HttpClientName).SendAsync(message, cancellationToken);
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

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("The payment provider rejected {What} with status {StatusCode}", what, status);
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
}
