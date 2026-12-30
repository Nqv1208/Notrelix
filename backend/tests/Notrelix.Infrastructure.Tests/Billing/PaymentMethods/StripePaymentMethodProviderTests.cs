using System.Net;
using Microsoft.Extensions.Logging;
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
        Func<HttpRequestMessage, HttpResponseMessage> respond, string? secretKey = FakeKey, string? appBase = "https://app.example.test",
        ILogger<StripePaymentMethodProvider>? logger = null)
    {
        var transport = new Transport(respond);
        var client = new HttpClient(transport) { BaseAddress = StripeBillingProvider.BaseAddress };
        var frontend = Microsoft.Extensions.Options.Options.Create(new FrontendOptions { AppBaseUrl = new Uri(appBase ?? "https://unused.example.test") });
        var provider = new StripePaymentMethodProvider(
            new Factory(client), new Monitor(new StripeBillingOptions { SecretKey = secretKey }), frontend,
            logger ?? NullLogger<StripePaymentMethodProvider>.Instance);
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
            // The API version this adapter pins refuses the older name, payment_method_types.
            .And.Contain("allowed_payment_method_types[0]=card").And.NotContain("&payment_method_types")
            .And.Contain("success_url=https://app.example.test/workspaces/abc/billing?payment-method=success&setup={CHECKOUT_SESSION_ID}");
        body.Should().NotContain("card[").And.NotContain("cvc").And.NotContain("number");
    }

    private sealed class Lines : ILogger<StripePaymentMethodProvider>
    {
        public List<string> Written { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Written.Add(formatter(state, exception));
    }

    [Fact]
    public async Task ARefusedCall_LogsWhichFieldWasRefused_AndNeverTheMessage()
    {
        var lines = new Lines();
        var (provider, _) = Build(
            _ =>
            {
                var refused = Json(HttpStatusCode.BadRequest,
                    """{"error":{"type":"invalid_request_error","code":"parameter_unknown","param":"payment_method_types","message":"payer@example.com sent it"}}""");
                refused.Headers.Add("Request-Id", "req_trace1");
                return refused;
            },
            logger: lines);

        await provider.CreateSetupSessionAsync(Setup(), CancellationToken.None);

        lines.Written.Should().ContainSingle().Which.Should().Contain("invalid_request_error").And.Contain("parameter_unknown")
            .And.Contain("payment_method_types").And.Contain("req_trace1").And.NotContain("payer@example.com");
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

        var result = await provider.SetDefaultAsync(new SetProviderDefaultMethod("cus_test_1", null, "pm_test_visa"), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        transport.Requests.Single().RequestUri!.AbsolutePath.Should().Be("/v1/customers/cus_test_1");
        Uri.UnescapeDataString(transport.Bodies.Single()).Should().Be("invoice_settings[default_payment_method]=pm_test_visa");
    }

    [Fact]
    public async Task ADefaultWithASubscription_ChangesTheSubscriptionsOwnCardFirst_BecauseThatIsTheOneCharged()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, "{\"id\":\"x\"}"));

        var result = await provider.SetDefaultAsync(new SetProviderDefaultMethod("cus_test_1", "sub_test_1", "pm_test_visa"), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        transport.Requests.Select(r => r.RequestUri!.AbsolutePath).Should().Equal("/v1/subscriptions/sub_test_1", "/v1/customers/cus_test_1");
        transport.Bodies[0].Should().Be("default_payment_method=pm_test_visa");
        transport.Requests.Should().OnlyContain(r => !r.Headers.Contains("Idempotency-Key"), "a stored provider failure would answer every retry");
    }

    [Fact]
    public async Task ASubscriptionTheProviderRefusesToChange_FailsTheChange_AndLeavesTheCustomerAlone()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.BadRequest, "{}"));

        var result = await provider.SetDefaultAsync(new SetProviderDefaultMethod("cus_test_1", "sub_test_1", "pm_test_visa"), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Rejected);
        transport.Requests.Should().ContainSingle();
    }

    private const string TwoCards = """
        {"object":"list","has_more":false,"data":[
          {"id":"pm_test_visa","type":"card","billing_details":{"email":"lan@example.com"},
           "card":{"brand":"visa","last4":"4821","exp_month":8,"exp_year":2028}},
          {"id":"pm_test_mc","type":"card","card":{"brand":"mastercard","last4":"4444","exp_month":1,"exp_year":2027}}]}
        """;

    [Theory]
    [InlineData("sub_test_1", "\"pm_test_mc\"", "pm_test_mc")]
    [InlineData("sub_test_1", "null", "pm_test_visa")]
    [InlineData(null, "null", "pm_test_visa")]
    public async Task ReadingTheCards_NamesTheOneThatIsCharged_TheSubscriptionsOwnBeforeTheCustomers(
        string? subscriptionId, string subscriptionCard, string expected)
    {
        var (provider, _) = Build(request => request.RequestUri!.AbsolutePath switch
        {
            "/v1/customers/cus_test_1/payment_methods" => Json(HttpStatusCode.OK, TwoCards),
            "/v1/subscriptions/sub_test_1" => Json(HttpStatusCode.OK, "{\"default_payment_method\":" + subscriptionCard + "}"),
            "/v1/customers/cus_test_1" => Json(HttpStatusCode.OK, "{\"invoice_settings\":{\"default_payment_method\":\"pm_test_visa\"}}"),
            _ => throw new InvalidOperationException("unexpected path"),
        });

        var result = await provider.ReadCardsAsync("cus_test_1", subscriptionId, CancellationToken.None);

        result.Value!.DefaultMethodId.Should().Be(expected);
        result.Value.Cards.Should().Equal(
            new ProviderCard("pm_test_visa", "visa", "4821", 8, 2028), new ProviderCard("pm_test_mc", "mastercard", "4444", 1, 2027));
    }

    [Fact]
    public async Task APartialCardList_IsNotRead_BecauseTheMissingCardsWouldLookRemoved()
    {
        var (provider, _) = Build(_ => Json(HttpStatusCode.OK, "{\"has_more\":true,\"data\":[]}"));

        var result = await provider.ReadCardsAsync("cus_test_1", null, CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Malformed);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "{}")]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"The payment method you provided is not attached to a customer.\"}}")]
    public async Task ACardThatIsAlreadyGone_CountsAsDetached(HttpStatusCode status, string body)
    {
        var (provider, _) = Build(_ => Json(status, body));

        var result = await provider.DetachAsync("pm_test_visa", CancellationToken.None);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task AServerError_IsRetryable_AndARejection_IsNot()
    {
        var (busy, _) = Build(_ => Json(HttpStatusCode.BadGateway, "{}"));
        var (rejected, _) = Build(_ => Json(HttpStatusCode.PaymentRequired, "{}"));

        var first = await busy.DetachAsync("pm_test_visa", CancellationToken.None);
        var second = await rejected.DetachAsync("pm_test_visa", CancellationToken.None);

        first.Retryable.Should().BeTrue();
        second.Retryable.Should().BeFalse();
        second.ErrorCode.Should().Be(BillingProviderErrors.Rejected);
    }
}
