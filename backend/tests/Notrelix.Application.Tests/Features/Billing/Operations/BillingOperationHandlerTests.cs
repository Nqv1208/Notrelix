using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Operations.Commands.OpenBillingPortal;
using Notrelix.Application.Features.Billing.Operations.Commands.StartBillingCheckout;
using Notrelix.Application.Features.Billing.Operations.Queries.GetBillingOperation;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Billing.Operations;

public class BillingOperationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid OperationId = Guid.CreateVersion7();

    private readonly Mock<IBillingOperationRequestStore> _store = new();
    private readonly Mock<ICurrentRequestContext> _requestContext = new();
    private readonly Mock<IDateTimeProvider> _clock = new();

    public BillingOperationHandlerTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _requestContext.Setup(c => c.RequireAccountId()).Returns(AccountId);
        _requestContext.Setup(c => c.UserId).Returns(UserId);
    }

    private void Records(BillingOperationKind kind, string? plan, BillingOperationRequestOutcome outcome, BillingOperationStatus status = BillingOperationStatus.Pending) =>
        _store.Setup(s => s.RecordAsync(AccountId, WorkspaceId, UserId, OperationId, kind, plan, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordedBillingOperation(outcome, OperationId, status, plan is null ? null : "pro"));

    private StartBillingCheckoutCommandHandler Checkout() => new(_store.Object, _requestContext.Object, _clock.Object);

    private OpenBillingPortalCommandHandler Portal() => new(_store.Object, _requestContext.Object, _clock.Object);

    [Fact]
    public async Task A_checkout_is_accepted_as_a_pending_operation_without_a_link()
    {
        Records(BillingOperationKind.Checkout, "pro", BillingOperationRequestOutcome.Accepted);

        var result = await Checkout().Handle(new StartBillingCheckoutCommand(WorkspaceId, OperationId, "Pro"), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("Pending", result.Data!.Status);
        Assert.Equal("Checkout", result.Data.Kind);
        Assert.Null(result.Data.Url);
    }

    [Fact]
    public async Task A_repeat_returns_the_same_operation()
    {
        Records(BillingOperationKind.Checkout, "pro", BillingOperationRequestOutcome.Existing);

        var result = await Checkout().Handle(new StartBillingCheckoutCommand(WorkspaceId, OperationId, "Pro"), CancellationToken.None);

        Assert.Equal(OperationId, result.Data!.Id);
    }

    [Theory]
    [InlineData(BillingOperationRequestOutcome.IdConflict, "billing.operation.id-conflict")]
    [InlineData(BillingOperationRequestOutcome.AlreadySubscribed, "billing.operation.already-subscribed")]
    [InlineData(BillingOperationRequestOutcome.NotPurchasable, "billing.operation.plan-not-purchasable")]
    public async Task A_refused_checkout_carries_a_stable_error(BillingOperationRequestOutcome outcome, string code)
    {
        Records(BillingOperationKind.Checkout, "pro", outcome);

        var result = await Checkout().Handle(new StartBillingCheckoutCommand(WorkspaceId, OperationId, "Pro"), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(code, result.TypedErrors[0].Code);
    }

    [Fact]
    public async Task An_empty_operation_id_or_plan_code_is_refused_before_the_store()
    {
        var noOperation = await Checkout().Handle(new StartBillingCheckoutCommand(WorkspaceId, Guid.Empty, "pro"), CancellationToken.None);
        var noPlan = await Checkout().Handle(new StartBillingCheckoutCommand(WorkspaceId, OperationId, "  "), CancellationToken.None);
        var noPortalId = await Portal().Handle(new OpenBillingPortalCommand(WorkspaceId, Guid.Empty), CancellationToken.None);

        Assert.All(new[] { noOperation, noPlan, noPortalId }, r => Assert.Equal("billing.operation.invalid", r.TypedErrors[0].Code));
        _store.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_portal_without_a_customer_is_refused()
    {
        Records(BillingOperationKind.Portal, null, BillingOperationRequestOutcome.NoCustomer);

        var result = await Portal().Handle(new OpenBillingPortalCommand(WorkspaceId, OperationId), CancellationToken.None);

        Assert.Equal("billing.operation.no-customer", result.TypedErrors[0].Code);
    }

    [Fact]
    public void Only_who_may_manage_billing_may_start_a_checkout_or_open_the_portal_and_who_may_read_billing_reads_an_operation()
    {
        Assert.Equal(PermissionAction.ManageBilling, new StartBillingCheckoutCommand(WorkspaceId, OperationId, "Pro").Action);
        Assert.Equal(PermissionAction.ManageBilling, new OpenBillingPortalCommand(WorkspaceId, OperationId).Action);
        Assert.Equal(PermissionAction.ViewBilling, new GetBillingOperationQuery(WorkspaceId, OperationId).Action);
    }

    private GetBillingOperationQueryHandler Reader(List<BillingOperation> rows)
    {
        var context = new Mock<IBillingDbContext>();
        context.Setup(c => c.BillingOperations).Returns(TestBillingDbSet.Create(rows).Object);
        return new GetBillingOperationQueryHandler(context.Object, _requestContext.Object, _clock.Object);
    }

    private static BillingOperation Pending(Guid accountId) => BillingOperation.Create(
        OperationId, accountId, WorkspaceId, UserId, BillingOperationKind.Checkout, Guid.CreateVersion7(), "pro", Now);

    [Fact]
    public async Task A_pending_operation_reads_as_pending_never_as_success()
    {
        var result = await Reader([Pending(AccountId)]).Handle(new GetBillingOperationQuery(WorkspaceId, OperationId), CancellationToken.None);

        Assert.Equal("Pending", result.Data!.Status);
        Assert.Null(result.Data.Url);
    }

    [Fact]
    public async Task A_settled_operation_carries_its_link_until_it_expires()
    {
        var operation = Pending(AccountId);
        operation.TryClaim(Now);
        operation.MarkSucceeded("https://checkout.stripe.com/c/pay/cs_test_1", Now);

        var fresh = await Reader([operation]).Handle(new GetBillingOperationQuery(WorkspaceId, OperationId), CancellationToken.None);

        Assert.Equal("Succeeded", fresh.Data!.Status);
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_test_1", fresh.Data.Url);
        Assert.Equal(Now + BillingOperation.LinkLifetime, fresh.Data.ExpiresAt);

        _clock.Setup(c => c.UtcNow).Returns(Now + BillingOperation.LinkLifetime);
        var stale = await Reader([operation]).Handle(new GetBillingOperationQuery(WorkspaceId, OperationId), CancellationToken.None);
        Assert.Null(stale.Data!.Url);
    }

    [Fact]
    public async Task Another_reader_of_billing_sees_the_status_but_never_the_hosted_link()
    {
        var operation = Pending(AccountId);
        operation.TryClaim(Now);
        operation.MarkSucceeded("https://billing.stripe.com/p/session/test_1", Now);
        var otherReader = Guid.CreateVersion7();
        _requestContext.Setup(c => c.UserId).Returns(otherReader);

        var seen = await Reader([operation]).Handle(new GetBillingOperationQuery(WorkspaceId, OperationId), CancellationToken.None);

        Assert.Equal("Succeeded", seen.Data!.Status);
        Assert.Null(seen.Data.Url);
        Assert.Null(seen.Data.ExpiresAt);
    }

    [Fact]
    public async Task An_operation_of_another_account_or_an_unknown_id_is_not_found()
    {
        var other = Reader([Pending(Guid.CreateVersion7())]);

        var foreign = await other.Handle(new GetBillingOperationQuery(WorkspaceId, OperationId), CancellationToken.None);
        var unknown = await other.Handle(new GetBillingOperationQuery(WorkspaceId, Guid.CreateVersion7()), CancellationToken.None);

        Assert.Equal("billing.operation.not-found", foreign.TypedErrors[0].Code);
        Assert.Equal("billing.operation.not-found", unknown.TypedErrors[0].Code);
    }
}
