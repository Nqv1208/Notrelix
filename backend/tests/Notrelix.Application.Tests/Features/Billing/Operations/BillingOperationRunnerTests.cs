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

        public Task SucceedAsync(Guid operationId, string url, CancellationToken ct) { Calls.Add("succeed"); SuccessUrl = url; return Task.CompletedTask; }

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

    private static ClaimedBillingOperation Claimed(BillingOperationKind kind, string? family = "pro") =>
        new(Guid.Parse("11111111-2222-4333-8444-555555555555"), AccountId, WorkspaceId, kind, family, 1);

    private static BillingOperationRunner Runner(FakeStore store, FakeProvider provider) =>
        new(store, provider, new FixedClock(), NullLogger<BillingOperationRunner>.Instance);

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
        var runner = new BillingOperationRunner(new ListingStore(store, id), provider, new FixedClock(), NullLogger<BillingOperationRunner>.Instance);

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
        public Task SucceedAsync(Guid operationId, string url, CancellationToken ct) => inner.SucceedAsync(operationId, url, ct);
        public Task FailAsync(Guid operationId, string code, CancellationToken ct) => inner.FailAsync(operationId, code, ct);
        public Task RetryLaterAsync(Guid operationId, string code, CancellationToken ct) => inner.RetryLaterAsync(operationId, code, ct);
    }
}
