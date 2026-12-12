using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Infrastructure.Configuration;
using Notrelix.Infrastructure.Billing.Stripe;

namespace Notrelix.Infrastructure.Tests.Billing.Stripe;

/// <summary>
/// The Stripe adapter over a fake transport: the request it sends (fixed host, pinned version, idempotency key, form body, bearer
/// key) and how each provider answer maps to a result. No request reaches Stripe. The key is a fake.
/// </summary>
public class StripeBillingProviderTests
{
    private const string FakeKey = "sk_test_fake";
    private static readonly Guid AccountId = Guid.Parse("3f1c2a4e-5b6d-4e7f-8a9b-0c1d2e3f4a5b");

    private sealed class Transport(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            return respond(request);
        }
    }

    private sealed class Factory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private static (StripeBillingProvider Provider, Transport Transport) Build(
        Func<HttpRequestMessage, HttpResponseMessage> respond, string? secretKey = FakeKey, Uri? appBase = null)
    {
        var transport = new Transport(respond);
        var client = new HttpClient(transport) { BaseAddress = StripeBillingProvider.BaseAddress, Timeout = StripeBillingProvider.RequestTimeout };
        var provider = new StripeBillingProvider(
            new Factory(client),
            new Monitor(new StripeBillingOptions
            {
                SecretKey = secretKey,
                Prices = new(StringComparer.OrdinalIgnoreCase) { ["pro"] = "price_test_pro" },
            }),
            Microsoft.Extensions.Options.Options.Create(new FrontendOptions { AppBaseUrl = appBase ?? new Uri("https://app.example.test/") }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<StripeBillingProvider>.Instance);
        return (provider, transport);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    private static CreateProviderCustomer Request(string key = "notrelix-billing-customer-abc") => new(key, AccountId);

    [Fact]
    public async Task WithoutASecretKey_NoRequestLeaves_AndTheCallFailsClosedAsNotConfigured()
    {
        var (provider, transport) = Build(_ => throw new InvalidOperationException("must not be called"), secretKey: null);

        var result = await provider.CreateCustomerAsync(Request(), CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.ErrorCode.Should().Be(BillingProviderErrors.NotConfigured);
        result.Retryable.Should().BeFalse();
        transport.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task ACreate_IsSentToTheFixedHost_WithTheBearerKey_PinnedVersion_IdempotencyKey_AndAFormBody()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, "{\"id\":\"cus_test_123\",\"object\":\"customer\"}"));

        var result = await provider.CreateCustomerAsync(Request("notrelix-billing-customer-key-1"), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Value.Should().Be(new ProviderCustomer("cus_test_123"));

        var sent = transport.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri.Should().Be(new Uri("https://api.stripe.com/v1/customers"));
        sent.Headers.Authorization.Should().Be(new AuthenticationHeaderValue("Bearer", FakeKey));
        sent.Headers.GetValues("Stripe-Version").Should().ContainSingle().Which.Should().Be(StripeBillingProvider.ApiVersion);
        sent.Headers.GetValues("Idempotency-Key").Should().ContainSingle().Which.Should().Be("notrelix-billing-customer-key-1");
        sent.Content!.Headers.ContentType!.MediaType.Should().Be("application/x-www-form-urlencoded");
        transport.Bodies.Should().ContainSingle().Which.Should().Be($"metadata%5Bnotrelix_account_id%5D={AccountId:D}");
    }

    [Fact]
    public async Task AConflictWithACallStillInFlight_IsBusy_AndRetryable()
    {
        var (provider, _) = Build(_ => Json(HttpStatusCode.Conflict, "{\"error\":{\"type\":\"idempotency_error\"}}"));

        var result = await provider.CreateCustomerAsync(Request(), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Busy);
        result.Retryable.Should().BeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData((HttpStatusCode)429)]
    public async Task AProviderOutage_IsUnavailable_AndRetryable(HttpStatusCode status)
    {
        var (provider, _) = Build(_ => Json(status, "{}"));

        var result = await provider.CreateCustomerAsync(Request(), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Unavailable);
        result.Retryable.Should().BeTrue();
    }

    [Fact]
    public async Task AClientError_IsRejected_AndNotRetryable()
    {
        var (provider, _) = Build(_ => Json(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"bad\"}}"));

        var result = await provider.CreateCustomerAsync(Request(), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Rejected);
        result.Retryable.Should().BeFalse();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"id\":\"pi_not_a_customer\"}")]
    [InlineData("{\"id\":42}")]
    [InlineData("not json")]
    public async Task ASuccessWithoutACustomerId_IsMalformed(string body)
    {
        var (provider, _) = Build(_ => Json(HttpStatusCode.OK, body));

        var result = await provider.CreateCustomerAsync(Request(), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Malformed);
        result.Retryable.Should().BeFalse();
    }

    [Fact]
    public async Task AnUnreachableProvider_IsUnavailable_AndRetryable_AndNoFailureCarriesTheKey()
    {
        var (provider, _) = Build(_ => throw new HttpRequestException("connection refused"));

        var result = await provider.CreateCustomerAsync(Request(), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Unavailable);
        result.Retryable.Should().BeTrue();
        result.ErrorCode.Should().NotContain(FakeKey);
    }

    private const string WorkspacePath = "/workspaces/7a8b9c0d-1e2f-4a3b-8c4d-5e6f7a8b9c0d/billing";

    private static CreateProviderCheckout Checkout(string family = "pro", string path = WorkspacePath) =>
        new("notrelix-billing-operation-op1", AccountId, "cus_test_123", family, path);

    private static string Decode(string body) => Uri.UnescapeDataString(body.Replace('+', ' '));

    [Fact]
    public async Task ACheckout_IsSent_WithTheMappedPrice_TheOperationKey_AndReturnAddressesFromTheConfiguredApp()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, "{\"id\":\"cs_test_1\",\"url\":\"https://checkout.stripe.com/c/pay/cs_test_1\"}"));

        var result = await provider.CreateCheckoutSessionAsync(Checkout(), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Value.Should().Be(new ProviderHostedSession("https://checkout.stripe.com/c/pay/cs_test_1"));
        var sent = transport.Requests.Should().ContainSingle().Subject;
        sent.RequestUri.Should().Be(new Uri("https://api.stripe.com/v1/checkout/sessions"));
        sent.Headers.GetValues("Idempotency-Key").Should().ContainSingle().Which.Should().Be("notrelix-billing-operation-op1");
        var body = Decode(transport.Bodies.Single());
        body.Should().Contain("mode=subscription").And.Contain("customer=cus_test_123")
            .And.Contain("line_items[0][price]=price_test_pro").And.Contain("line_items[0][quantity]=1")
            .And.Contain($"success_url=https://app.example.test{WorkspacePath}?checkout=success")
            .And.Contain($"cancel_url=https://app.example.test{WorkspacePath}?checkout=canceled")
            .And.Contain($"subscription_data[metadata][notrelix_account_id]={AccountId:D}");
    }

    [Fact]
    public async Task APlanFamilyWithoutAProviderPrice_FailsClosed_WithoutARequest()
    {
        var (provider, transport) = Build(_ => throw new InvalidOperationException("must not be called"));

        var result = await provider.CreateCheckoutSessionAsync(Checkout(family: "enterprise"), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.PlanNotMapped);
        result.Retryable.Should().BeFalse();
        transport.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task WithoutAnAppAddress_OrWithAnExternalReturnPath_NoHostedSessionIsRequested()
    {
        var (provider, transport) = Build(_ => throw new InvalidOperationException("must not be called"), appBase: null);
        var (noBase, noBaseTransport) = Build(_ => throw new InvalidOperationException("must not be called"), appBase: new Uri("/relative", UriKind.Relative));

        (await provider.CreateCheckoutSessionAsync(Checkout(path: "https://evil.example/x"), CancellationToken.None))
            .ErrorCode.Should().Be(BillingProviderErrors.NotConfigured);
        (await noBase.CreatePortalSessionAsync(new CreateProviderPortal("k", "cus_1", WorkspacePath), CancellationToken.None))
            .ErrorCode.Should().Be(BillingProviderErrors.NotConfigured);
        transport.Requests.Should().BeEmpty();
        noBaseTransport.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task APortalSession_IsSent_ForTheCustomer_WithAReturnAddress()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, "{\"url\":\"https://billing.stripe.com/p/session/test_1\"}"));

        var result = await provider.CreatePortalSessionAsync(new CreateProviderPortal("notrelix-billing-operation-op2", "cus_test_123", WorkspacePath), CancellationToken.None);

        result.Value.Should().Be(new ProviderHostedSession("https://billing.stripe.com/p/session/test_1"));
        transport.Requests.Single().RequestUri.Should().Be(new Uri("https://api.stripe.com/v1/billing_portal/sessions"));
        Decode(transport.Bodies.Single()).Should().Contain("customer=cus_test_123").And.Contain($"return_url=https://app.example.test{WorkspacePath}");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"url\":\"http://checkout.stripe.com/c/pay/x\"}")]
    [InlineData("{\"url\":\"https://evil.example/c/pay/x\"}")]
    [InlineData("{\"url\":\"https://stripe.com.evil.example/x\"}")]
    [InlineData("{\"url\":42}")]
    public async Task AHostedLink_OutsideTheProvidersOwnDomain_IsNeverAccepted(string body)
    {
        var (provider, _) = Build(_ => Json(HttpStatusCode.OK, body));

        var checkout = await provider.CreateCheckoutSessionAsync(Checkout(), CancellationToken.None);
        var portal = await provider.CreatePortalSessionAsync(new CreateProviderPortal("k", "cus_1", WorkspacePath), CancellationToken.None);

        checkout.ErrorCode.Should().Be(BillingProviderErrors.Malformed);
        portal.ErrorCode.Should().Be(BillingProviderErrors.Malformed);
        checkout.Retryable.Should().BeFalse();
    }

    [Fact]
    public async Task AHostedSession_WithoutASecretKey_FailsClosed()
    {
        var (provider, transport) = Build(_ => throw new InvalidOperationException("must not be called"), secretKey: null);

        (await provider.CreateCheckoutSessionAsync(Checkout(), CancellationToken.None)).ErrorCode.Should().Be(BillingProviderErrors.NotConfigured);
        (await provider.CreatePortalSessionAsync(new CreateProviderPortal("k", "cus_1", WorkspacePath), CancellationToken.None)).ErrorCode.Should().Be(BillingProviderErrors.NotConfigured);
        transport.Requests.Should().BeEmpty();
    }

    private sealed class Monitor(StripeBillingOptions value) : IOptionsMonitor<StripeBillingOptions>
    {
        public StripeBillingOptions CurrentValue => value;
        public StripeBillingOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<StripeBillingOptions, string?> listener) => null;
    }
}
