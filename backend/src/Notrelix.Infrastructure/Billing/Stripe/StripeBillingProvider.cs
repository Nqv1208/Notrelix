using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Notrelix.Application.Features.Billing.Provider;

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
    ILogger<StripeBillingProvider> logger) : IBillingProvider
{
    public const string HttpClientName = "notrelix-billing-stripe";

    /// <summary>The pinned API version. Stripe does not allow downgrades; move it deliberately, with the response changes reviewed.</summary>
    public const string ApiVersion = "2026-11-18.endive";

    public static readonly Uri BaseAddress = new("https://api.stripe.com/");
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    public async Task<BillingProviderResult<ProviderCustomer>> CreateCustomerAsync(
        CreateProviderCustomer request, CancellationToken cancellationToken)
    {
        var secretKey = options.CurrentValue.SecretKey;
        if (string.IsNullOrWhiteSpace(secretKey))
            return BillingProviderResult<ProviderCustomer>.Failure(BillingProviderErrors.NotConfigured, retryable: false);

        using var message = new HttpRequestMessage(HttpMethod.Post, "v1/customers");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secretKey);
        message.Headers.Add("Stripe-Version", ApiVersion);
        message.Headers.Add("Idempotency-Key", request.IdempotencyKey);
        message.Content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("metadata[notrelix_account_id]", request.AccountId.ToString("D")),
        ]);

        try
        {
            using var response = await httpClients.CreateClient(HttpClientName).SendAsync(message, cancellationToken);
            return await ReadCustomerAsync(response, cancellationToken);
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("The payment provider could not be reached to create a customer");
            return BillingProviderResult<ProviderCustomer>.Failure(BillingProviderErrors.Unavailable, retryable: true);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("The payment provider did not answer in time to create a customer");
            return BillingProviderResult<ProviderCustomer>.Failure(BillingProviderErrors.Unavailable, retryable: true);
        }
    }

    private async Task<BillingProviderResult<ProviderCustomer>> ReadCustomerAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        if (response.StatusCode == HttpStatusCode.Conflict)
            return BillingProviderResult<ProviderCustomer>.Failure(BillingProviderErrors.Busy, retryable: true);
        if (status == 429 || status >= 500)
        {
            logger.LogWarning("The payment provider answered {StatusCode} to a customer creation", status);
            return BillingProviderResult<ProviderCustomer>.Failure(BillingProviderErrors.Unavailable, retryable: true);
        }

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("The payment provider rejected a customer creation with status {StatusCode}", status);
            return BillingProviderResult<ProviderCustomer>.Failure(BillingProviderErrors.Rejected, retryable: false);
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("id", out var id)
                && id.ValueKind == JsonValueKind.String
                && id.GetString() is { Length: > 0 } customerId
                && customerId.StartsWith("cus_", StringComparison.Ordinal)
                && customerId.Length <= 255)
            {
                return BillingProviderResult<ProviderCustomer>.Success(new ProviderCustomer(customerId));
            }
        }
        catch (JsonException)
        {
            // Handled below with the same failure as a body without a customer id.
        }

        logger.LogWarning("The payment provider answered a customer creation without a customer id");
        return BillingProviderResult<ProviderCustomer>.Failure(BillingProviderErrors.Malformed, retryable: false);
    }
}
