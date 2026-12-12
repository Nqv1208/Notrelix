using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Infrastructure.Billing.PaymentMethods;
using Notrelix.Infrastructure.Billing.Stripe;
using Notrelix.Infrastructure.Configuration;

namespace Notrelix.Infrastructure.Tests.Billing.PaymentMethods;

/// <summary>
/// The Stripe adapter for payment methods over a fake transport: the request it sends (hosted setup mode, no card fields, the
/// customer, the application's own return address) and how each answer maps. Only the safe facts of a card are read. No request
/// reaches Stripe; the key is a fake.
/// </summary>
public class StripePaymentMethodProviderTests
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

    private sealed class Monitor(StripeBillingOptions value) : IOptionsMonitor<StripeBillingOptions>
    {
        public StripeBillingOptions CurrentValue => value;
        public StripeBillingOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<StripeBillingOptions, string?> listener) => null;
    }

    private static (StripePaymentMethodProvider Provider, Transport Transport) Build(
        Func<HttpRequestMessage, HttpResponseMessage> respond, string? secretKey = FakeKey, string? appBase = "https://app.example.test")
    {
        var transport = new Transport(respond);
        var client = new HttpClient(transport) { BaseAddress = StripeBillingProvider.BaseAddress };
        var frontend = Microsoft.Extensions.Options.Options.Create(new FrontendOptions { AppBaseUrl = new Uri(appBase ?? "https://unused.example.test") });
        var provider = new StripePaymentMethodProvider(
            new Factory(client), new Monitor(new StripeBillingOptions { SecretKey = secretKey }), frontend,
            NullLogger<StripePaymentMethodProvider>.Instance);
        return (provider, transport);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    private static CreateProviderSetupSession Setup() =>
        new("notrelix-payment-method-setup-k1", AccountId, "cus_test_1", "/workspaces/abc/billing");

    private const string CompleteSession = """
        {"id":"cs_test_a1","mode":"setup","status":"complete","customer":"cus_test_1",
         "setup_intent":{"status":"succeeded","payment_method":{"id":"pm_test_visa","type":"card",
           "card":{"brand":"visa","last4":"4821","exp_month":8,"exp_year":2028,"fingerprint":"abc","number":"4242424242424242"}}}}
        """;

    [Fact]
    public async Task WithoutASecretKey_NoRequestLeaves()
    {
        var (provider, transport) = Build(_ => throw new InvalidOperationException("must not be called"), secretKey: null);

        var result = await provider.CreateSetupSessionAsync(Setup(), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.NotConfigured);
        transport.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task AHostedSetup_IsCreatedInSetupMode_ForTheCustomer_WithTheApplicationsOwnReturnAddress_AndNoCardFields()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, "{\"id\":\"cs_test_a1\",\"url\":\"https://checkout.stripe.com/c/pay/cs_test_a1\"}"));

        var result = await provider.CreateSetupSessionAsync(Setup(), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Value!.Url.Should().StartWith("https://checkout.stripe.com/");
        var request = transport.Requests.Single();
        request.Method.Should().Be(HttpMethod.Post);
        request.RequestUri!.AbsolutePath.Should().Be("/v1/checkout/sessions");
        request.Headers.GetValues("Idempotency-Key").Single().Should().Be("notrelix-payment-method-setup-k1");
        var body = Uri.UnescapeDataString(transport.Bodies.Single());
        body.Should().Contain("mode=setup").And.Contain("customer=cus_test_1")
            .And.Contain("success_url=https://app.example.test/workspaces/abc/billing?payment-method=success&setup={CHECKOUT_SESSION_ID}");
        body.Should().NotContain("card[").And.NotContain("cvc").And.NotContain("number");
    }

    [Fact]
    public async Task AHostedAddressOutsideTheProvidersDomain_IsNeverHandedOn()
    {
        var (provider, _) = Build(_ => Json(HttpStatusCode.OK, "{\"url\":\"https://evil.example.test/pay\"}"));

        var result = await provider.CreateSetupSessionAsync(Setup(), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Malformed);
    }

    [Fact]
    public async Task ACompletedSetup_ReturnsOnlyTheSafeFactsOfTheCard()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, CompleteSession));

        var result = await provider.ReadSetupAsync("cs_test_a1", CancellationToken.None);

        result.Value.Should().Be(new ProviderSetupOutcome("cus_test_1", true, new ProviderCard("pm_test_visa", "visa", "4821", 8, 2028)));
        transport.Requests.Single().Method.Should().Be(HttpMethod.Get);
        transport.Requests.Single().RequestUri!.PathAndQuery.Should().Contain("/v1/checkout/sessions/cs_test_a1");
    }

    [Fact]
    public async Task AnUnfinishedSetup_HasNoCard()
    {
        var (provider, _) = Build(_ => Json(HttpStatusCode.OK, "{\"mode\":\"setup\",\"status\":\"open\",\"customer\":\"cus_test_1\"}"));

        var result = await provider.ReadSetupAsync("cs_test_a1", CancellationToken.None);

        result.Value.Should().Be(new ProviderSetupOutcome("cus_test_1", false, null));
    }

    [Fact]
    public async Task AnUnknownSetup_IsAnOutcomeWithoutACustomer_NotAnError()
    {
        var (provider, _) = Build(_ => Json(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"resource_missing\"}}"));

        var result = await provider.ReadSetupAsync("cs_test_a1", CancellationToken.None);

        result.Value.Should().Be(new ProviderSetupOutcome(null, false, null));
    }

    [Theory]
    [InlineData("../v1/customers")]
    [InlineData("cs_test_a1?x=1")]
    [InlineData("pm_not_a_session")]
    public async Task AnIdThatIsNotTheProvidersShape_NeverReachesAPath(string id)
    {
        var (provider, transport) = Build(_ => throw new InvalidOperationException("must not be called"));

        var result = await provider.ReadSetupAsync(id, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Rejected);
        transport.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task TheDefaultCard_IsSetOnTheCustomersInvoiceSettings()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, "{\"id\":\"cus_test_1\"}"));

        var result = await provider.SetDefaultAsync(new SetProviderDefaultMethod("k", "cus_test_1", "pm_test_visa"), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        transport.Requests.Single().RequestUri!.AbsolutePath.Should().Be("/v1/customers/cus_test_1");
        Uri.UnescapeDataString(transport.Bodies.Single()).Should().Be("invoice_settings[default_payment_method]=pm_test_visa");
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "{}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"The payment method you provided is not attached to a customer.\"}}")]
    public async Task ACardThatIsAlreadyGone_CountsAsDetached(HttpStatusCode status, string body)
    {
        var (provider, _) = Build(_ => Json(status, body));

        var result = await provider.DetachAsync(new DetachProviderMethod("k", "pm_test_visa"), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task AServerError_IsRetryable_AndARejection_IsNot()
    {
        var (busy, _) = Build(_ => Json(HttpStatusCode.BadGateway, "{}"));
        var (rejected, _) = Build(_ => Json(HttpStatusCode.PaymentRequired, "{}"));

        var first = await busy.DetachAsync(new DetachProviderMethod("k", "pm_test_visa"), CancellationToken.None);
        var second = await rejected.DetachAsync(new DetachProviderMethod("k", "pm_test_visa"), CancellationToken.None);

        first.Retryable.Should().BeTrue();
        second.Retryable.Should().BeFalse();
        second.ErrorCode.Should().Be(BillingProviderErrors.Rejected);
    }
}
