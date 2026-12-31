using Notrelix.Application.Features.Billing.InvoiceProfiles;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Tests.Features.Billing.Operations;

public class BillingOperationRunnerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.Parse("3f1c2a4e-5b6d-4e7f-8a9b-0c1d2e3f4a5b");
    private static readonly Guid WorkspaceId = Guid.Parse("7a8b9c0d-1e2f-4a3b-8c4d-5e6f7a8b9c0d");

    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => Now;
    }

    private sealed class FakeStore : IBillingOperationWorkStore
    {
        public ClaimedBillingOperation? Claim { get; set; }
        public string? Customer { get; set; }
        public List<string> Calls { get; } = [];
        public string? SuccessUrl { get; private set; }
        public string? FailureCode { get; private set; }
        public string? RetryCode { get; private set; }

        public Task<IReadOnlyList<Guid>> ListDueAsync(DateTimeOffset now, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Guid>>(Claim is null ? [] : [Claim.Id]);

        public Task<ClaimedBillingOperation?> ClaimAsync(Guid operationId, CancellationToken ct)
        {
            Calls.Add("claim");
            return Task.FromResult(Claim);
        }

        public Task<string?> FindCustomerAsync(Guid accountId, CancellationToken ct) => Task.FromResult(Customer);

        public Task<string> StoreCustomerOnceAsync(Guid accountId, string id, DateTimeOffset at, CancellationToken ct)
        {
            Calls.Add("store-customer");
            Customer = id;
            return Task.FromResult(id);
        }

        public Task SucceedAsync(Guid operationId, string? url, CancellationToken ct) { Calls.Add("succeed"); SuccessUrl = url; return Task.CompletedTask; }

        public ProviderScheduledChange? Recorded { get; private set; }

        public Task SucceedDowngradeAsync(Guid operationId, ProviderScheduledChange change, CancellationToken ct)
        {
            Calls.Add("downgrade");
            Recorded = change;
            return Task.CompletedTask;
        }

        public Task SucceedScheduleReleasedAsync(Guid operationId, CancellationToken ct)
        {
            Calls.Add("released");
            return Task.CompletedTask;
        }

        public Task FailAsync(Guid operationId, string code, CancellationToken ct) { Calls.Add("fail"); FailureCode = code; return Task.CompletedTask; }

        public Task RetryLaterAsync(Guid operationId, string code, CancellationToken ct) { Calls.Add("retry"); RetryCode = code; return Task.CompletedTask; }
    }

    private sealed class FakeProvider : IBillingProvider
    {
        public BillingProviderResult<ProviderCustomer> CustomerResult { get; set; } = BillingProviderResult<ProviderCustomer>.Success(new("cus_new"));
        public BillingProviderResult<ProviderHostedSession> SessionResult { get; set; } =
            BillingProviderResult<ProviderHostedSession>.Success(new("https://checkout.stripe.com/c/pay/cs_test_1"));
        public List<CreateProviderCheckout> Checkouts { get; } = [];
        public List<CreateProviderPortal> Portals { get; } = [];
        public int CustomerCalls { get; private set; }

        public Task<BillingProviderResult<ProviderCustomer>> CreateCustomerAsync(CreateProviderCustomer request, CancellationToken ct)
        {
            CustomerCalls++;
            return Task.FromResult(CustomerResult);
        }

        public Task<BillingProviderResult<ProviderHostedSession>> CreateCheckoutSessionAsync(CreateProviderCheckout request, CancellationToken ct)
        {
            Checkouts.Add(request);
            return Task.FromResult(SessionResult);
        }

        public Task<BillingProviderResult<ProviderHostedSession>> CreatePortalSessionAsync(CreateProviderPortal request, CancellationToken ct)
        {
            Portals.Add(request);
            return Task.FromResult(SessionResult);
        }
    }

    private sealed class FakeInvoices : IBillingInvoiceProvider
    {
        public BillingProviderResult<ProviderInvoicePayment> PaymentResult { get; set; } =
            BillingProviderResult<ProviderInvoicePayment>.Success(new(null));
        public BillingProviderResult<ProviderHostedSession> DocumentResult { get; set; } =
            BillingProviderResult<ProviderHostedSession>.Success(new("https://pay.stripe.com/invoice/acct_1/test_1/pdf?s=ap"));
        public List<PayProviderInvoice> Payments { get; } = [];
        public List<string> Documents { get; } = [];
        public List<string> Asked { get; } = [];
        public BillingProviderResult<ProviderInvoiceState> State { get; set; } =
            BillingProviderResult<ProviderInvoiceState>.Success(new("paid"));

        public Task<BillingProviderResult<ProviderInvoiceState>> GetInvoiceStateAsync(string providerInvoiceId, CancellationToken ct)
        {
            Asked.Add(providerInvoiceId);
            return Task.FromResult(State);
        }

        public Task<BillingProviderResult<ProviderInvoicePayment>> PayInvoiceAsync(PayProviderInvoice request, CancellationToken ct)
        {
            Payments.Add(request);
            return Task.FromResult(PaymentResult);
        }

        public Task<BillingProviderResult<ProviderHostedSession>> GetInvoiceDocumentAsync(string providerInvoiceId, CancellationToken ct)
        {
            Documents.Add(providerInvoiceId);
            return Task.FromResult(DocumentResult);
        }
    }

    private sealed class FakeSubscriptions : IBillingSubscriptionProvider
    {
        public Task<BillingProviderResult<ProviderSubscriptions>> ListSubscriptionsAsync(string providerCustomerId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public BillingProviderResult<ProviderSubscriptionTerms>? Result { get; set; }
        public List<SetProviderCancellation> Changes { get; } = [];

        public Task<BillingProviderResult<ProviderSubscriptionTerms>> SetCancelAtPeriodEndAsync(SetProviderCancellation request, CancellationToken ct)
        {
            Changes.Add(request);
            return Task.FromResult(Result ?? BillingProviderResult<ProviderSubscriptionTerms>.Success(new(request.CancelAtPeriodEnd)));
        }

        public Task<BillingProviderResult<ProviderSubscriptionQuantity>> SetQuantityAsync(
            string providerSubscriptionId, int quantity, CancellationToken ct, string? providerScheduleId = null) =>
            throw new NotSupportedException();

        public bool CanSell(string planFamily) => true;
        public List<SchedulePlanChange> Schedules { get; } = [];
        public List<string> Releases { get; } = [];
        public BillingProviderResult<ProviderScheduledChange>? Scheduled { get; set; }

        public Task<BillingProviderResult<ProviderScheduledChange>> SchedulePlanChangeAsync(SchedulePlanChange request, CancellationToken ct)
        {
            Schedules.Add(request);
            return Task.FromResult(Scheduled ?? BillingProviderResult<ProviderScheduledChange>.Success(new("sub_sched_1", DateTimeOffset.UnixEpoch)));
        }

        public Task<BillingProviderResult<ProviderScheduleReleased>> ReleaseScheduleAsync(string providerScheduleId, CancellationToken ct)
        {
            Releases.Add(providerScheduleId);
            return Task.FromResult(BillingProviderResult<ProviderScheduleReleased>.Success(new(providerScheduleId)));
        }
    }

    [Fact]
    public async Task ADowngrade_IsRecordedOnlyWhenTheProviderConfirmedIt_AndItsCancellationReleasesTheSchedule()
    {
        var claim = Claimed(BillingOperationKind.PlanDowngrade, "team") with { ProviderSubscriptionId = "sub_1" };
        var store = new FakeStore { Claim = claim };
        var subscriptions = new FakeSubscriptions
        {
            Scheduled = BillingProviderResult<ProviderScheduledChange>.Failure(BillingProviderErrors.Unavailable, retryable: true),
        };

        (await Runner(store, new FakeProvider(), subscriptions: subscriptions).RunOnceAsync(10, CancellationToken.None)).Retrying.Should().Be(1);
        store.Recorded.Should().BeNull("an answer that never came confirms nothing");

        subscriptions.Scheduled = null;
        await Runner(store, new FakeProvider(), subscriptions: subscriptions).RunOnceAsync(10, CancellationToken.None);
        store.Recorded!.ScheduleId.Should().Be("sub_sched_1");
        subscriptions.Schedules.Should().HaveCount(2).And.OnlyContain(r => r == new SchedulePlanChange(
            "notrelix-billing-operation-" + claim.Id.ToString("D"), "sub_1", "team"), "a retry reaches the provider with the same key");

        store.Claim = claim with { Kind = BillingOperationKind.PlanDowngradeCancel, ProviderScheduleId = "sub_sched_1" };
        await Runner(store, new FakeProvider(), subscriptions: subscriptions).RunOnceAsync(10, CancellationToken.None);
        subscriptions.Releases.Should().Equal("sub_sched_1");
        store.Calls[^1].Should().Be("released");
    }

    private static ClaimedBillingOperation OfInvoice(BillingOperationKind kind, string? providerInvoiceId = "in_1") =>
        Claimed(kind, null) with { ProviderInvoiceId = providerInvoiceId };

    private static ClaimedBillingOperation Claimed(BillingOperationKind kind, string? family = "pro") =>
        new(Guid.Parse("11111111-2222-4333-8444-555555555555"), AccountId, WorkspaceId, kind, family, 1);

    private static BillingOperationRunner Runner(
        FakeStore store, FakeProvider provider, FakeInvoices? invoices = null, FakeSubscriptions? subscriptions = null,
        InvoiceProfileSyncRunner? details = null) =>
        new(store, provider, invoices ?? new FakeInvoices(), subscriptions ?? new FakeSubscriptions(), new FixedClock(), details ?? NoDetails(), NullLogger<BillingOperationRunner>.Instance);

    private static InvoiceProfileSyncRunner NoDetails() => Details(new FakeDetailStore(), new FakeDetails());

    private static InvoiceProfileSyncRunner Details(FakeDetailStore store, FakeDetails provider) =>
        new(store, provider, NullLogger<InvoiceProfileSyncRunner>.Instance);

    private static UnsentInvoiceProfile Unsent(long version = 2) => new(
        AccountId, "cus_1", new InvoiceProfileFields("Acme", "0101", "1 Road", "Hanoi", "VN", "bill@acme.test"), version);

    [Theory]
    [InlineData(null, false, 1)]
    [InlineData(BillingProviderErrors.Rejected, false, 1)]
    [InlineData(BillingProviderErrors.Unavailable, true, 0)]
    public async Task ACheckout_SendsTheUnsentInvoiceDetailsFirst_AndOnlyAnUnsettledSendStopsIt(
        string? error, bool retryable, int checkouts)
    {
        var store = new FakeStore { Claim = Claimed(BillingOperationKind.Checkout), Customer = "cus_1" };
        var provider = new FakeProvider();
        var details = new FakeDetails { Error = error, Retryable = retryable };
        var sent = new FakeDetailStore(Unsent());

        await Runner(store, provider, details: Details(sent, details)).RunOnceAsync(10, CancellationToken.None);

        details.Sent.Should().ContainSingle().Which.ProviderCustomerId.Should().Be("cus_1");
        sent.Marked.Should().HaveCount(error is null ? 1 : 0);
        provider.Checkouts.Should().HaveCount(checkouts);
    }

    [Fact]
    public async Task ThePass_SendsEachUnsentProfile_AndStopsWhenTheProviderIsAway()
    {
        var store = new FakeDetailStore(Unsent(3), Unsent(4));
        var provider = new FakeDetails();

        (await Details(store, provider).RunOnceAsync(10, CancellationToken.None)).Should().Be(2);
        store.Marked.Should().Equal((AccountId, 3L), (AccountId, 4L));

        var away = new FakeDetails { Error = BillingProviderErrors.Unavailable, Retryable = true };
        (await Details(new FakeDetailStore(Unsent(), Unsent()), away).RunOnceAsync(10, CancellationToken.None)).Should().Be(0);
        away.Sent.Should().ContainSingle();
    }

    private sealed class FakeDetailStore(params UnsentInvoiceProfile[] unsent) : IInvoiceProfileSyncStore
    {
        public List<(Guid, long)> Marked { get; } = [];
        public Task<IReadOnlyList<UnsentInvoiceProfile>> ListUnsentAsync(int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<UnsentInvoiceProfile>>(unsent);
        public Task<UnsentInvoiceProfile?> FindUnsentAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(unsent.FirstOrDefault());
        public Task MarkSentAsync(Guid accountId, long version, CancellationToken cancellationToken)
        {
            Marked.Add((accountId, version));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDetails : IBillingCustomerDetailsProvider
    {
        public string? Error { get; init; }
        public bool Retryable { get; init; }
        public List<UpdateProviderCustomerDetails> Sent { get; } = [];
        public Task<BillingProviderResult<ProviderCustomer>> UpdateCustomerDetailsAsync(
            UpdateProviderCustomerDetails request, CancellationToken cancellationToken)
        {
            Sent.Add(request);
            return Task.FromResult(Error is null
                ? BillingProviderResult<ProviderCustomer>.Success(new ProviderCustomer(request.ProviderCustomerId))
                : BillingProviderResult<ProviderCustomer>.Failure(Error, Retryable));
        }
    }

    [Fact]
    public async Task ACheckout_ForAnAccountWithACustomer_CallsTheProviderOnceWithTheOperationAsKey_AndStoresTheLink()
    {
        var store = new FakeStore { Claim = Claimed(BillingOperationKind.Checkout), Customer = "cus_1" };
        var provider = new FakeProvider();

        var summary = await Runner(store, provider).RunOnceAsync(10, CancellationToken.None);

        summary.Succeeded.Should().Be(1);
        provider.CustomerCalls.Should().Be(0, "the customer already exists");
        var sent = provider.Checkouts.Should().ContainSingle().Subject;
        sent.IdempotencyKey.Should().Be("notrelix-billing-operation-11111111-2222-4333-8444-555555555555");
        sent.ProviderCustomerId.Should().Be("cus_1");
        sent.PlanFamily.Should().Be("pro");
        sent.ReturnPath.Should().Be($"/workspaces/{WorkspaceId:D}/billing", "the return address is chosen here, never taken from a request");
        store.SuccessUrl.Should().Be("https://checkout.stripe.com/c/pay/cs_test_1");
    }

    [Fact]
    public async Task ACheckout_ChargesForEveryMember_WithAKeyOfItsOwnPerNumber()
    {
        var store = new FakeStore { Claim = Claimed(BillingOperationKind.Checkout) with { MemberSeats = 7 }, Customer = "cus_1" };
        var provider = new FakeProvider();

        await Runner(store, provider).RunOnceAsync(10, CancellationToken.None);

        var sent = provider.Checkouts.Should().ContainSingle().Subject;
        sent.Quantity.Should().Be(7);
        sent.IdempotencyKey.Should().Be(
            "notrelix-billing-operation-11111111-2222-4333-8444-555555555555-7", "the provider refuses a known key with another quantity");
    }

    [Fact]
    public async Task ACheckout_ForAnAccountWithoutACustomer_CreatesAndStoresTheCustomerFirst()
    {
        var store = new FakeStore { Claim = Claimed(BillingOperationKind.Checkout) };
        var provider = new FakeProvider();

        await Runner(store, provider).RunOnceAsync(10, CancellationToken.None);

        provider.CustomerCalls.Should().Be(1);
        store.Calls.Should().ContainInOrder("claim", "store-customer", "succeed");
        provider.Checkouts.Single().ProviderCustomerId.Should().Be("cus_new");
    }

    [Fact]
    public async Task APortal_ForAnAccountWithoutACustomer_Fails_AndNeverCreatesOne()
    {
        var store = new FakeStore { Claim = Claimed(BillingOperationKind.Portal, null) };
        var provider = new FakeProvider();

        var summary = await Runner(store, provider).RunOnceAsync(10, CancellationToken.None);

        summary.Failed.Should().Be(1);
        provider.CustomerCalls.Should().Be(0);
        provider.Portals.Should().BeEmpty();
        store.FailureCode.Should().Be(BillingOperationRunner.NoCustomerCode);
    }

    [Fact]
    public async Task APortal_OpensASession_ForTheStoredCustomer()
    {
        var store = new FakeStore { Claim = Claimed(BillingOperationKind.Portal, null), Customer = "cus_9" };
        var provider = new FakeProvider();

        await Runner(store, provider).RunOnceAsync(10, CancellationToken.None);

        provider.Portals.Should().ContainSingle().Which.ProviderCustomerId.Should().Be("cus_9");
        store.SuccessUrl.Should().NotBeNull();
    }

    [Fact]
    public async Task ARetryableProviderFailure_LeavesTheOperationForALaterAttempt_NotFailed()
    {
        var store = new FakeStore { Claim = Claimed(BillingOperationKind.Checkout), Customer = "cus_1" };
        var provider = new FakeProvider { SessionResult = BillingProviderResult<ProviderHostedSession>.Failure(BillingProviderErrors.Unavailable, true) };

        var summary = await Runner(store, provider).RunOnceAsync(10, CancellationToken.None);

        summary.Retrying.Should().Be(1);
        store.RetryCode.Should().Be(BillingProviderErrors.Unavailable);
        store.FailureCode.Should().BeNull();
    }

    [Fact]
    public async Task AFinalProviderFailure_FailsTheOperation_WithTheStableCode()
    {
        var store = new FakeStore { Claim = Claimed(BillingOperationKind.Checkout), Customer = "cus_1" };
        var provider = new FakeProvider { SessionResult = BillingProviderResult<ProviderHostedSession>.Failure(BillingProviderErrors.PlanNotMapped, false) };

        var summary = await Runner(store, provider).RunOnceAsync(10, CancellationToken.None);

        summary.Failed.Should().Be(1);
        store.FailureCode.Should().Be(BillingProviderErrors.PlanNotMapped);
        store.SuccessUrl.Should().BeNull();
    }

    [Fact]
    public async Task ACustomerCreationFailure_NeverReachesTheCheckout()
    {
        var store = new FakeStore { Claim = Claimed(BillingOperationKind.Checkout) };
        var provider = new FakeProvider { CustomerResult = BillingProviderResult<ProviderCustomer>.Failure(BillingProviderErrors.NotConfigured, false) };

        await Runner(store, provider).RunOnceAsync(10, CancellationToken.None);

        provider.Checkouts.Should().BeEmpty();
        store.FailureCode.Should().Be(BillingProviderErrors.NotConfigured);
    }

    [Fact]
    public async Task AnOperationAnotherPassHolds_IsSkipped_WithoutAProviderCall()
    {
        var store = new FakeStore();
        var id = Guid.NewGuid();
        var provider = new FakeProvider();
        var runner = new BillingOperationRunner(new ListingStore(store, id), provider, new FakeInvoices(), new FakeSubscriptions(), new FixedClock(), NoDetails(), NullLogger<BillingOperationRunner>.Instance);

        var summary = await runner.RunOnceAsync(10, CancellationToken.None);

        summary.Skipped.Should().Be(1);
        provider.Checkouts.Should().BeEmpty();
    }

    private sealed class ListingStore(FakeStore inner, Guid id) : IBillingOperationWorkStore
    {
        public Task<IReadOnlyList<Guid>> ListDueAsync(DateTimeOffset now, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<Guid>>([id]);
        public Task<ClaimedBillingOperation?> ClaimAsync(Guid operationId, CancellationToken ct) => inner.ClaimAsync(operationId, ct);
        public Task<string?> FindCustomerAsync(Guid accountId, CancellationToken ct) => inner.FindCustomerAsync(accountId, ct);
        public Task<string> StoreCustomerOnceAsync(Guid accountId, string customerId, DateTimeOffset at, CancellationToken ct) => inner.StoreCustomerOnceAsync(accountId, customerId, at, ct);
        public Task SucceedAsync(Guid operationId, string? url, CancellationToken ct) => inner.SucceedAsync(operationId, url, ct);
        public Task SucceedDowngradeAsync(Guid operationId, ProviderScheduledChange change, CancellationToken ct) => inner.SucceedDowngradeAsync(operationId, change, ct);
        public Task SucceedScheduleReleasedAsync(Guid operationId, CancellationToken ct) => inner.SucceedScheduleReleasedAsync(operationId, ct);
        public Task FailAsync(Guid operationId, string code, CancellationToken ct) => inner.FailAsync(operationId, code, ct);
        public Task RetryLaterAsync(Guid operationId, string code, CancellationToken ct) => inner.RetryLaterAsync(operationId, code, ct);
    }

    [Theory]
    [InlineData("paid", 2, "succeed")]
    [InlineData("open", 2, "retry")]
    [InlineData("open", 4, "fail")]
    [InlineData("void", 2, "fail")]
    public async Task APaymentWithNoKnownOutcome_IsResolvedByAskingTheProvider_NeverBySendingItAgain(string status, int attempt, string settled)
    {
        var store = new FakeStore { Claim = OfInvoice(BillingOperationKind.InvoicePayment) with { Attempt = attempt } };
        var invoices = new FakeInvoices { State = BillingProviderResult<ProviderInvoiceState>.Success(new(status)) };

        await Runner(store, new FakeProvider(), invoices).RunOnceAsync(10, CancellationToken.None);

        invoices.Payments.Should().BeEmpty();
        invoices.Asked.Should().Equal("in_1");
        store.Calls[^1].Should().Be(settled);
    }

    [Fact]
    public async Task AnInvoicePayment_IsAskedOnceWithTheOperationAsKey_AndSucceedsWithNothingToOpen()
    {
        var store = new FakeStore { Claim = OfInvoice(BillingOperationKind.InvoicePayment) };
        var provider = new FakeProvider();
        var invoices = new FakeInvoices();

        var summary = await Runner(store, provider, invoices).RunOnceAsync(10, CancellationToken.None);

        summary.Succeeded.Should().Be(1);
        invoices.Payments.Should().ContainSingle().Which.Should().Be(
            new PayProviderInvoice("notrelix-billing-operation-11111111-2222-4333-8444-555555555555", "in_1"));
        store.SuccessUrl.Should().BeNull();
        provider.CustomerCalls.Should().Be(0, "an issued invoice already belongs to a customer");
        store.Calls.Should().Equal("claim", "succeed");
    }

    [Fact]
    public async Task APaymentTheBankWantsConfirmed_HandsOutTheProvidersPage()
    {
        var store = new FakeStore { Claim = OfInvoice(BillingOperationKind.InvoicePayment) };
        var invoices = new FakeInvoices { PaymentResult = BillingProviderResult<ProviderInvoicePayment>.Success(new("https://invoice.stripe.com/i/acct_1/test_1")) };

        await Runner(store, new FakeProvider(), invoices).RunOnceAsync(10, CancellationToken.None);

        store.SuccessUrl.Should().Be("https://invoice.stripe.com/i/acct_1/test_1");
    }

    [Theory]
    [InlineData(BillingProviderErrors.Declined, false)]
    [InlineData(BillingProviderErrors.Unavailable, true)]
    public async Task APaymentThatDidNotGoThrough_FailsWhenRefused_AndIsTriedAgainWhenUnsettled(string code, bool retryable)
    {
        var store = new FakeStore { Claim = OfInvoice(BillingOperationKind.InvoicePayment) };
        var invoices = new FakeInvoices { PaymentResult = BillingProviderResult<ProviderInvoicePayment>.Failure(code, retryable) };

        await Runner(store, new FakeProvider(), invoices).RunOnceAsync(10, CancellationToken.None);

        store.FailureCode.Should().Be(retryable ? null : code);
        store.RetryCode.Should().Be(retryable ? code : null);
    }

    [Fact]
    public async Task AnInvoiceDocument_HandsOutTheProvidersLink()
    {
        var store = new FakeStore { Claim = OfInvoice(BillingOperationKind.InvoiceDocument) };
        var invoices = new FakeInvoices();

        await Runner(store, new FakeProvider(), invoices).RunOnceAsync(10, CancellationToken.None);

        invoices.Documents.Should().Equal("in_1");
        invoices.Payments.Should().BeEmpty();
        store.SuccessUrl.Should().StartWith("https://pay.stripe.com/invoice/");
    }

    [Theory]
    [InlineData(BillingOperationKind.InvoicePayment)]
    [InlineData(BillingOperationKind.InvoiceDocument)]
    public async Task AnOperationWhoseInvoiceIsGone_Fails_WithNoProviderCall(BillingOperationKind kind)
    {
        var store = new FakeStore { Claim = OfInvoice(kind, null) };
        var invoices = new FakeInvoices();

        var summary = await Runner(store, new FakeProvider(), invoices).RunOnceAsync(10, CancellationToken.None);

        summary.Failed.Should().Be(1);
        store.FailureCode.Should().Be(BillingOperationRunner.NoInvoiceCode);
        invoices.Payments.Should().BeEmpty();
        invoices.Documents.Should().BeEmpty();
    }

    private static ClaimedBillingOperation OfSubscription(BillingOperationKind kind, string? providerSubscriptionId = "sub_1") =>
        Claimed(kind, null) with { ProviderSubscriptionId = providerSubscriptionId };

    [Theory]
    [InlineData(BillingOperationKind.SubscriptionCancel, true)]
    [InlineData(BillingOperationKind.SubscriptionResume, false)]
    public async Task AChangeOfTheSubscription_IsAskedOnceWithTheOperationAsKey_AndHasNothingToOpen(BillingOperationKind kind, bool ends)
    {
        var store = new FakeStore { Claim = OfSubscription(kind) };
        var provider = new FakeProvider();
        var subscriptions = new FakeSubscriptions();

        var summary = await Runner(store, provider, subscriptions: subscriptions).RunOnceAsync(10, CancellationToken.None);

        summary.Succeeded.Should().Be(1);
        subscriptions.Changes.Should().Equal(new SetProviderCancellation(
            "notrelix-billing-operation-11111111-2222-4333-8444-555555555555", "sub_1", ends));
        store.Calls.Should().Equal("claim", "succeed");
        store.SuccessUrl.Should().BeNull();
        provider.CustomerCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(BillingProviderErrors.Unavailable, true)]
    [InlineData(BillingProviderErrors.NotApplied, false)]
    public async Task AChangeTheProviderDidNotTake_IsRetriedOnlyWhenItMayStillSettle(string code, bool retryable)
    {
        var store = new FakeStore { Claim = OfSubscription(BillingOperationKind.SubscriptionCancel) };
        var subscriptions = new FakeSubscriptions { Result = BillingProviderResult<ProviderSubscriptionTerms>.Failure(code, retryable) };

        await Runner(store, new FakeProvider(), subscriptions: subscriptions).RunOnceAsync(10, CancellationToken.None);

        (retryable ? store.RetryCode : store.FailureCode).Should().Be(code);
        store.Calls.Should().Equal("claim", retryable ? "retry" : "fail");
    }

    [Fact]
    public async Task AChangeOfASubscriptionTheProviderDoesNotKnow_FailsWithoutACall()
    {
        var store = new FakeStore { Claim = OfSubscription(BillingOperationKind.SubscriptionCancel, null) };
        var subscriptions = new FakeSubscriptions();

        await Runner(store, new FakeProvider(), subscriptions: subscriptions).RunOnceAsync(10, CancellationToken.None);

        store.FailureCode.Should().Be(BillingOperationRunner.NoSubscriptionCode);
        subscriptions.Changes.Should().BeEmpty();
    }
}
