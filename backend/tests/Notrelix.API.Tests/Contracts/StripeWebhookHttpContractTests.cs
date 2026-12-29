using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.Application.Features.Billing.Webhooks;

namespace Notrelix.API.Tests.Contracts;

/// <summary>
/// HTTP contract of the payment provider webhook, with CSRF enforcement on and no user: a verified delivery is 200 and stored
/// once; a bad or missing signature, or an empty body, is 400 with no body; no signing secret is 503; a body over 1 MiB is 413
/// before it is verified. The signature is computed here, never by calling a provider.
/// </summary>
public class StripeWebhookHttpContractTests
{
    private const string Route = "/api/v1/billing/webhooks/stripe";
    private const string Secret = "whsec_test_fake";
    private const string Body = "{\"id\":\"evt_http_1\",\"type\":\"invoice.paid\",\"created\":1799683190,\"data\":{\"object\":{\"id\":\"in_http_1\"}}}";

    private sealed class RecordingStore : IBillingWebhookReceiptStore
    {
        public List<VerifiedBillingEvent> Stored { get; } = [];

        public Task<Notrelix.Application.Features.Billing.Webhooks.BillingReceiptOutcome> StoreAsync(
            VerifiedBillingEvent verifiedEvent, CancellationToken cancellationToken)
        {
            lock (Stored) Stored.Add(verifiedEvent);
            return Task.FromResult(Notrelix.Application.Features.Billing.Webhooks.BillingReceiptOutcome.Stored);
        }
    }

    private sealed class Factory(string? secret, RecordingStore store) : CsrfEnabledApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Billing:Stripe:WebhookSecret"] = secret,
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IBillingWebhookReceiptStore>();
                services.AddSingleton<IBillingWebhookReceiptStore>(store);
            });
        }
    }

    private static string Sign(long timestamp, string body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));

    private static string FreshHeader(string body)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return $"t={timestamp},v1={Sign(timestamp, body)}";
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string body, string? signature)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)),
        };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        if (signature is not null) request.Headers.Add("Stripe-Signature", signature);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task AVerifiedDelivery_IsStored_AndAnswersOkWithNoBody()
    {
        var store = new RecordingStore();
        using var client = new Factory(Secret, store).CreateClient();

        using var response = await PostAsync(client, Body, FreshHeader(Body));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
        store.Stored.Should().ContainSingle().Which.ProviderEventId.Should().Be("evt_http_1");
    }

    [Theory]
    [InlineData("bad")]
    [InlineData(null)]
    public async Task ABadOrMissingSignature_IsBadRequest_WithNoBody_AndNothingStored(string? signature)
    {
        var store = new RecordingStore();
        using var client = new Factory(Secret, store).CreateClient();

        using var response = await PostAsync(client, Body, signature is null ? null : $"t=1,v1={signature}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty("a refusal says nothing about why");
        store.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task AnEmptyBody_IsBadRequest_WithNoBody()
    {
        var store = new RecordingStore();
        using var client = new Factory(Secret, store).CreateClient();

        using var response = await PostAsync(client, string.Empty, "t=1,v1=00");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task WithNoSigningSecretConfigured_TheEndpointIsServiceUnavailable_AndStoresNothing()
    {
        var store = new RecordingStore();
        using var client = new Factory(null, store).CreateClient();

        using var response = await PostAsync(client, Body, FreshHeader(Body));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        store.Stored.Should().BeEmpty();
    }

    [Fact]
    public async Task ABodyOverOneMebibyte_IsPayloadTooLarge_BeforeItIsVerified()
    {
        var store = new RecordingStore();
        using var client = new Factory(Secret, store).CreateClient();
        var oversized = new string('a', 1024 * 1024 + 1);

        using var response = await PostAsync(client, oversized, "t=1,v1=00");

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        store.Stored.Should().BeEmpty();
    }
}
