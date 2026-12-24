using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Application.Features.Billing.Subscriptions.Commands.CancelSubscription;
using Notrelix.Application.Features.Billing.Subscriptions.Commands.ResumeSubscription;
using Notrelix.Domain.Billing.Operations;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Billing.Subscriptions;

/// <summary>Ending and keeping a subscription only store a request; the store's own rules are proven on the real database roles.</summary>
public class SubscriptionChangeCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid OperationId = Guid.CreateVersion7();

    private readonly Mock<IBillingSubscriptionOperationStore> _store = new();
    private readonly Mock<ICurrentRequestContext> _requestContext = new();
    private readonly Mock<IDateTimeProvider> _clock = new();

    public SubscriptionChangeCommandHandlerTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _requestContext.Setup(c => c.RequireAccountId()).Returns(AccountId);
        _requestContext.Setup(c => c.UserId).Returns(UserId);
    }

    private void Records(BillingOperationKind kind, BillingOperationRequestOutcome outcome, Guid? stored) =>
        _store.Setup(s => s.RecordAsync(AccountId, WorkspaceId, UserId, OperationId, kind, 7, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordedSubscriptionOperation(outcome, stored, BillingOperationStatus.Pending));

    private Task<Result<SubscriptionChangeDto>> Send(BillingOperationKind kind, Guid? operation = null) =>
        kind == BillingOperationKind.SubscriptionCancel
            ? new CancelSubscriptionCommandHandler(_store.Object, _requestContext.Object, _clock.Object)
                .Handle(new CancelSubscriptionCommand(WorkspaceId, operation ?? OperationId, 7), CancellationToken.None)
            : new ResumeSubscriptionCommandHandler(_store.Object, _requestContext.Object, _clock.Object)
                .Handle(new ResumeSubscriptionCommand(WorkspaceId, operation ?? OperationId, 7), CancellationToken.None);

    [Theory]
    [InlineData(BillingOperationKind.SubscriptionCancel)]
    [InlineData(BillingOperationKind.SubscriptionResume)]
    public async Task An_accepted_change_is_an_operation_to_poll_not_a_change_of_the_subscription(BillingOperationKind kind)
    {
        Records(kind, BillingOperationRequestOutcome.Accepted, OperationId);

        var result = await Send(kind);

        result.Data!.AlreadyInPlace.Should().BeFalse();
        (result.Data.Operation!.Id, result.Data.Operation.Kind, result.Data.Operation.Status).Should().Be((OperationId, kind.ToString(), "Pending"));
    }

    [Theory]
    [InlineData(BillingOperationKind.SubscriptionCancel)]
    [InlineData(BillingOperationKind.SubscriptionResume)]
    public async Task A_change_that_is_already_in_place_succeeds_with_nothing_to_wait_for(BillingOperationKind kind)
    {
        Records(kind, BillingOperationRequestOutcome.Unchanged, null);

        (await Send(kind)).Data.Should().Be(new SubscriptionChangeDto(true, null));
    }

    [Theory]
    [InlineData(BillingOperationRequestOutcome.IdConflict, "billing.operation.id-conflict")]
    [InlineData(BillingOperationRequestOutcome.ChangePending, "billing.subscription.change-pending")]
    [InlineData(BillingOperationRequestOutcome.StaleVersion, "billing.subscription.stale")]
    [InlineData(BillingOperationRequestOutcome.SubscriptionNotManaged, "billing.subscription.not-managed")]
    public async Task A_refused_change_is_a_conflict_with_a_stable_code(BillingOperationRequestOutcome outcome, string code)
    {
        Records(BillingOperationKind.SubscriptionCancel, outcome, null);

        var error = (await Send(BillingOperationKind.SubscriptionCancel)).TypedErrors.Single();

        (error.Code, error.Type).Should().Be((code, ApplicationErrorType.Conflict));
    }

    [Fact]
    public async Task An_empty_operation_id_is_refused_before_the_store()
    {
        (await Send(BillingOperationKind.SubscriptionCancel, Guid.Empty)).TypedErrors[0].Code.Should().Be("billing.operation.invalid");
        (await Send(BillingOperationKind.SubscriptionResume, Guid.Empty)).TypedErrors[0].Code.Should().Be("billing.operation.invalid");
        _store.VerifyNoOtherCalls();
    }

    [Fact]
    public void Ending_and_keeping_need_manage_billing()
    {
        new CancelSubscriptionCommand(WorkspaceId, OperationId, 7).Action.Should().Be(PermissionAction.ManageBilling);
        new ResumeSubscriptionCommand(WorkspaceId, OperationId, 7).Action.Should().Be(PermissionAction.ManageBilling);
    }
}
