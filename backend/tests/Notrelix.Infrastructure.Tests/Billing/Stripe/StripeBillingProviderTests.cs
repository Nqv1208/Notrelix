using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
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
        Func<HttpRequestMessage, HttpResponseMessage> respond, string? secretKey = FakeKey, Uri? appBase = null,
        ILogger<StripeBillingProvider>? logger = null)
    {
        var transport = new Transport(respond);
        var client = new HttpClient(transport) { BaseAddress = StripeBillingProvider.BaseAddress, Timeout = StripeBillingProvider.RequestTimeout };
        var provider = new StripeBillingProvider(
            new Factory(client),
            new Monitor(new StripeBillingOptions
            {
                SecretKey = secretKey,
                Prices = new(StringComparer.OrdinalIgnoreCase) { ["pro"] = "price_test_pro", ["team"] = "price_test_team" },
            }),
            Microsoft.Extensions.Options.Options.Create(new FrontendOptions { AppBaseUrl = appBase ?? new Uri("https://app.example.test/") }),
            logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<StripeBillingProvider>.Instance);
        return (provider, transport);
    }

    private sealed class Lines : ILogger<StripeBillingProvider>
    {
        public List<string> Written { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Written.Add(formatter(state, exception) + exception);
    }

    [Theory]
    [InlineData(HttpStatusCode.PaymentRequired)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.OK)]
    public async Task NothingTheProviderAnswers_IsLogged(HttpStatusCode status)
    {
        var lines = new Lines();
        var (provider, _) = Build(
            _ => Json(status, "{\"error\":{\"code\":\"card_declined\",\"message\":\"4242424242424242 cvc 123\"}}"), logger: lines);

        await provider.CreateCustomerAsync(Request(), CancellationToken.None);

        lines.Written.Should().NotBeEmpty();
        lines.Written.Should().NotContain(l => l.Contains("4242") || l.Contains("cvc") || l.Contains(FakeKey));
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

    private const string InvoicePage = "https://invoice.stripe.com/i/acct_1/test_abc?s=ap";
    private const string InvoicePdf = "https://pay.stripe.com/invoice/acct_1/test_abc/pdf?s=ap";

    [Fact]
    public async Task AnInvoicePayment_IsSentOnceWithItsKey_AndSaysOnlyThatTheProviderTookIt()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, "{\"id\":\"in_1\",\"object\":\"invoice\",\"status\":\"paid\"}"));

        var result = await provider.PayInvoiceAsync(new PayProviderInvoice("key-1", "in_1"), CancellationToken.None);

        result.Value.Should().Be(new ProviderInvoicePayment(null));
        var sent = transport.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri.Should().Be(new Uri("https://api.stripe.com/v1/invoices/in_1/pay"));
        sent.Headers.GetValues("Idempotency-Key").Should().Equal("key-1");
        transport.Bodies.Single().Should().BeEmpty();
    }

    [Theory]
    [InlineData("authentication_required")]
    [InlineData("invoice_payment_intent_requires_action")]
    [InlineData("payment_intent_action_required")]
    public async Task APaymentThatNeedsThePerson_ReturnsTheProvidersInvoicePage(string code)
    {
        var (provider, transport) = Build(request => request.Method == HttpMethod.Post
            ? Json(HttpStatusCode.PaymentRequired, $"{{\"error\":{{\"type\":\"card_error\",\"code\":\"{code}\"}}}}")
            : Json(HttpStatusCode.OK, $"{{\"object\":\"invoice\",\"hosted_invoice_url\":\"{InvoicePage}\"}}"));

        var result = await provider.PayInvoiceAsync(new PayProviderInvoice("key-1", "in_1"), CancellationToken.None);

        result.Value.Should().Be(new ProviderInvoicePayment(InvoicePage));
        transport.Requests.Select(r => (r.Method, r.RequestUri!.AbsolutePath)).Should().Equal(
            (HttpMethod.Post, "/v1/invoices/in_1/pay"), (HttpMethod.Get, "/v1/invoices/in_1"));
    }

    [Theory]
    [InlineData(HttpStatusCode.PaymentRequired, "{\"error\":{\"code\":\"card_declined\",\"message\":\"Your card 4242 was declined.\"}}", BillingProviderErrors.Declined, false)]
    [InlineData(HttpStatusCode.PaymentRequired, "not json", BillingProviderErrors.Declined, false)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"Invoice is already paid\"}}", BillingProviderErrors.Rejected, false)]
    [InlineData(HttpStatusCode.Conflict, "{}", BillingProviderErrors.Busy, true)]
    [InlineData(HttpStatusCode.BadGateway, "{}", BillingProviderErrors.Unavailable, true)]
    [InlineData(HttpStatusCode.OK, "{\"object\":\"charge\"}", BillingProviderErrors.Malformed, false)]
    public async Task ARefusedOrUnsettledPayment_MapsToAStableCode(HttpStatusCode status, string body, string code, bool retryable)
    {
        var (provider, _) = Build(_ => Json(status, body));

        var result = await provider.PayInvoiceAsync(new PayProviderInvoice("key-1", "in_1"), CancellationToken.None);

        result.ErrorCode.Should().Be(code);
        result.Retryable.Should().Be(retryable);
    }

    [Fact]
    public async Task AnInvoiceDocument_IsReadWithoutAnIdempotencyKey_AndItsLinkIsReturned()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, $"{{\"object\":\"invoice\",\"invoice_pdf\":\"{InvoicePdf}\"}}"));

        var result = await provider.GetInvoiceDocumentAsync("in_1", CancellationToken.None);

        result.Value.Should().Be(new ProviderHostedSession(InvoicePdf));
        var sent = transport.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Get);
        sent.RequestUri.Should().Be(new Uri("https://api.stripe.com/v1/invoices/in_1"));
        sent.Headers.Contains("Idempotency-Key").Should().BeFalse();
        sent.Headers.Authorization.Should().Be(new AuthenticationHeaderValue("Bearer", FakeKey));
    }

    [Theory]
    [InlineData("\"https://pay.stripe.com.evil.test/pdf\"")]
    [InlineData("\"https://evilstripe.com/pdf\"")]
    [InlineData("\"http://pay.stripe.com/invoice/pdf\"")]
    [InlineData("null")]
    public async Task AnInvoiceDocument_OutsideTheProvidersDomain_IsNeverHandedOut(string url)
    {
        var (provider, _) = Build(_ => Json(HttpStatusCode.OK, $"{{\"object\":\"invoice\",\"invoice_pdf\":{url}}}"));

        var result = await provider.GetInvoiceDocumentAsync("in_1", CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.Malformed);
    }

    [Theory]
    [InlineData("in_")]
    [InlineData("cus_1")]
    [InlineData("in_1/../../v1/refunds")]
    [InlineData("in_1?expand[]=customer")]
    public async Task AnIdThatIsNotAnInvoiceId_NeverReachesTheRequestPath(string id)
    {
        var (provider, transport) = Build(_ => throw new InvalidOperationException("must not be called"));

        (await provider.PayInvoiceAsync(new PayProviderInvoice("key-1", id), CancellationToken.None)).ErrorCode.Should().Be(BillingProviderErrors.Rejected);
        (await provider.GetInvoiceDocumentAsync(id, CancellationToken.None)).ErrorCode.Should().Be(BillingProviderErrors.Rejected);
        transport.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, "cancel_at_period_end=true")]
    [InlineData(false, "cancel_at_period_end=false")]
    public async Task EndingOrKeepingASubscription_SendsOneFlagWithTheKey_AndReadsTheAnswer(bool ends, string form)
    {
        var (provider, transport) = Build(_ => Json(
            HttpStatusCode.OK, $"{{\"id\":\"sub_1\",\"object\":\"subscription\",\"cancel_at_period_end\":{(ends ? "true" : "false")},\"cancel_at\":null}}"));

        var result = await provider.SetCancelAtPeriodEndAsync(new SetProviderCancellation("key-1", "sub_1", ends), CancellationToken.None);

        result.Value.Should().Be(new ProviderSubscriptionTerms(ends));
        var sent = transport.Requests.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri.Should().Be(new Uri("https://api.stripe.com/v1/subscriptions/sub_1"));
        sent.Headers.GetValues("Idempotency-Key").Should().Equal("key-1");
        transport.Bodies.Single().Should().Be(form, "no price, proration or refund is ever sent");
    }

    [Fact]
    public async Task KeepingASubscriptionThatStillEndsAtACancelDate_IsNotReportedAsDone()
    {
        var (provider, _) = Build(_ => Json(
            HttpStatusCode.OK, "{\"object\":\"subscription\",\"cancel_at_period_end\":false,\"cancel_at\":1798761600}"));

        var result = await provider.SetCancelAtPeriodEndAsync(new SetProviderCancellation("key-1", "sub_1", false), CancellationToken.None);

        result.ErrorCode.Should().Be(BillingProviderErrors.NotApplied);
        result.Retryable.Should().BeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "{}", BillingProviderErrors.Rejected, false)]
    [InlineData(HttpStatusCode.Conflict, "{}", BillingProviderErrors.Busy, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}", BillingProviderErrors.Unavailable, true)]
    [InlineData(HttpStatusCode.OK, "{\"object\":\"subscription\"}", BillingProviderErrors.Malformed, false)]
    [InlineData(HttpStatusCode.OK, "{\"object\":\"invoice\",\"cancel_at_period_end\":true}", BillingProviderErrors.Malformed, false)]
    public async Task ARefusedOrUnsettledSubscriptionChange_MapsToAStableCode(HttpStatusCode status, string body, string code, bool retryable)
    {
        var (provider, _) = Build(_ => Json(status, body));

        var result = await provider.SetCancelAtPeriodEndAsync(new SetProviderCancellation("key-1", "sub_1", true), CancellationToken.None);

        result.ErrorCode.Should().Be(code);
        result.Retryable.Should().Be(retryable);
    }

    [Theory]
    [InlineData("sub_")]
    [InlineData("in_1")]
    [InlineData("sub_1/../../v1/customers")]
    [InlineData("sub_1?expand[]=customer")]
    public async Task ASubscriptionIdOutsideTheProvidersShape_NeverReachesTheNetwork(string id)
    {
        var (provider, transport) = Build(_ => throw new InvalidOperationException("must not be called"));

        (await provider.SetCancelAtPeriodEndAsync(new SetProviderCancellation("key-1", id, true), CancellationToken.None))
            .ErrorCode.Should().Be(BillingProviderErrors.Rejected);
        transport.Requests.Should().BeEmpty();
    }

    private static string SubscriptionOf(params string[] items) =>
        "{\"object\":\"subscription\",\"items\":{\"data\":[" + string.Join(",", items) + "]}}";

    [Fact]
    public async Task ANewNumberOfMembers_IsSetOnTheOnlyLine_AndProratedOnTheNextInvoice()
    {
        var (provider, transport) = Build(request => request.Method == HttpMethod.Get
            ? Json(HttpStatusCode.OK, SubscriptionOf("{\"id\":\"si_1\",\"quantity\":3}"))
            : Json(HttpStatusCode.OK, "{\"object\":\"subscription_item\",\"id\":\"si_1\",\"quantity\":5}"));

        var result = await provider.SetQuantityAsync("sub_1", 5, CancellationToken.None);

        result.Value.Should().Be(new ProviderSubscriptionQuantity(5));
        transport.Requests.Select(r => $"{r.Method} {r.RequestUri}").Should().Equal(
            "GET https://api.stripe.com/v1/subscriptions/sub_1", "POST https://api.stripe.com/v1/subscription_items/si_1");
        transport.Bodies[1].Should().Be("quantity=5&proration_behavior=create_prorations");
    }

    [Fact]
    public async Task ANumberTheProviderAlreadyBills_ChangesNothing()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, SubscriptionOf("{\"id\":\"si_1\",\"quantity\":5}")));

        (await provider.SetQuantityAsync("sub_1", 5, CancellationToken.None)).Succeeded.Should().BeTrue();

        transport.Requests.Should().ContainSingle().Which.Method.Should().Be(HttpMethod.Get);
    }

    [Theory]
    [InlineData("sub_1", 5, BillingProviderErrors.Malformed, 1)]
    [InlineData("sub_1", 0, BillingProviderErrors.Rejected, 0)]
    [InlineData("sub_1/../x", 5, BillingProviderErrors.Rejected, 0)]
    public async Task ASubscriptionWithSeveralLines_OrAValueOutOfShape_IsLeftAlone(string id, int quantity, string code, int requests)
    {
        var (provider, transport) = Build(_ => Json(
            HttpStatusCode.OK, SubscriptionOf("{\"id\":\"si_1\",\"quantity\":3}", "{\"id\":\"si_2\",\"quantity\":1}")));

        (await provider.SetQuantityAsync(id, quantity, CancellationToken.None)).ErrorCode.Should().Be(code);

        transport.Requests.Should().HaveCount(requests);
        transport.Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get);
    }

    [Fact]
    public async Task TheSubscriptionsOfACustomer_AreReadWithTheEndedOnes_EachAsTheProviderDescribesIt()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, "{\"object\":\"list\",\"data\":[{\"id\":\"sub_1\"},{\"id\":\"sub_2\"}]}"));

        var result = await provider.ListSubscriptionsAsync("cus_1", CancellationToken.None);

        result.Value!.Objects.Should().Equal("{\"id\":\"sub_1\"}", "{\"id\":\"sub_2\"}");
        transport.Requests.Should().ContainSingle().Which.RequestUri
            .Should().Be(new Uri("https://api.stripe.com/v1/subscriptions?customer=cus_1&status=all&limit=100"));
        (await provider.ListSubscriptionsAsync("cus_1&status=x", CancellationToken.None)).ErrorCode
            .Should().Be(BillingProviderErrors.Rejected);
    }

    // ───────────────────────── A change at the period end (subscription schedules) ─────────────────────────

    private const long PeriodStart = 1_796_000_000;
    private const long PeriodEnd = 1_798_600_000;

    private static string PhaseOf(long start, long end, string price, int quantity) =>
        $$"""{"start_date":{{start}},"end_date":{{end}},"items":[{"price":"{{price}}","quantity":{{quantity}}}]}""";

    private static string ScheduleOf(string status, params string[] phases) =>
        $$"""{"id":"sub_sched_1","object":"subscription_schedule","status":"{{status}}","current_phase":{"start_date":{{PeriodStart}}},"phases":[{{string.Join(',', phases)}}]}""";

    private static string SubscriptionWith(string schedule, bool ending = false) =>
        $$"""{"id":"sub_1","object":"subscription","cancel_at_period_end":{{(ending ? "true" : "false")}},"schedule":{{schedule}}}""";

    private static readonly string Running = PhaseOf(PeriodStart, PeriodEnd, "price_test_pro", 3);
    private static readonly string Coming = PhaseOf(PeriodEnd, PeriodEnd + 2_592_000, "price_test_team", 3);

    [Fact]
    public async Task AScheduledChange_RepeatsTheRunningPeriod_AndBillsTheNewPriceFromTheBoundary_WithoutProration()
    {
        var (provider, transport) = Build(request => Json(HttpStatusCode.OK, request.RequestUri!.AbsolutePath switch
        {
            "/v1/subscriptions/sub_1" => SubscriptionWith("null"),
            "/v1/subscription_schedules" => ScheduleOf("active", Running),
            _ => ScheduleOf("active", Running, Coming),
        }));

        var result = await provider.SchedulePlanChangeAsync(new SchedulePlanChange("key-1", "sub_1", "team"), CancellationToken.None);

        result.Value.Should().Be(new ProviderScheduledChange("sub_sched_1", DateTimeOffset.FromUnixTimeSeconds(PeriodEnd)));
        Decode(transport.Bodies[1]).Should().Be("from_subscription=sub_1");
        Decode(transport.Bodies[2]).Should().Contain("end_behavior=release").And.Contain("proration_behavior=none")
            .And.Contain($"phases[0][end_date]={PeriodEnd}").And.Contain("phases[0][items][0][price]=price_test_pro")
            .And.Contain("phases[1][items][0][price]=price_test_team").And.Contain("phases[1][items][0][quantity]=3");
        transport.Requests[1].Headers.GetValues("Idempotency-Key").Should().Equal("key-1:schedule");
        transport.Requests[2].Headers.GetValues("Idempotency-Key").Should().Equal("key-1:phases:3");
    }

    [Fact]
    public async Task ASubscriptionThatIsEnding_OrAnUnmappedPlan_SchedulesNothing()
    {
        var (provider, transport) = Build(_ => Json(HttpStatusCode.OK, SubscriptionWith("null", ending: true)));

        (await provider.SchedulePlanChangeAsync(new SchedulePlanChange("k", "sub_1", "team"), CancellationToken.None))
            .ErrorCode.Should().Be(BillingProviderErrors.NotApplied);
        (await provider.SchedulePlanChangeAsync(new SchedulePlanChange("k", "sub_1", "unknown"), CancellationToken.None))
            .ErrorCode.Should().Be(BillingProviderErrors.PlanNotMapped);
        transport.Requests.Should().ContainSingle("only the subscription was read");
    }

    [Fact]
    public async Task ReleasingAScheduleThatIsOverAlready_IsASuccess()
    {
        var (provider, _) = Build(request => request.Method == HttpMethod.Post
            ? Json(HttpStatusCode.BadRequest, "{\"error\":{\"type\":\"invalid_request_error\"}}")
            : Json(HttpStatusCode.OK, ScheduleOf("released")));

        (await provider.ReleaseScheduleAsync("sub_sched_1", CancellationToken.None)).Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task AMemberChangeOnAScheduledSubscription_ReachesEveryPhase()
    {
        var now = PhaseOf(PeriodStart, PeriodEnd, "price_test_pro", 5);
        var (provider, transport) = Build(request => Json(HttpStatusCode.OK, request.Method == HttpMethod.Get
            ? ScheduleOf("active", Running, Coming)
            : ScheduleOf("active", now, PhaseOf(PeriodEnd, PeriodEnd + 2_592_000, "price_test_team", 5))));

        var result = await provider.SetQuantityAsync("sub_1", 5, CancellationToken.None, "sub_sched_1");

        result.Value!.Quantity.Should().Be(5);
        Decode(transport.Bodies[1]).Should().Contain("phases[0][items][0][quantity]=5").And.Contain("phases[1][items][0][quantity]=5")
            .And.Contain("proration_behavior=create_prorations");
        transport.Requests.Should().NotContain(r => r.RequestUri!.AbsolutePath.StartsWith("/v1/subscription_items", StringComparison.Ordinal));
    }

}
