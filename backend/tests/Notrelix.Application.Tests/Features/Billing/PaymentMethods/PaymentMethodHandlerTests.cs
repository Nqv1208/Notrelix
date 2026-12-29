using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Application.Features.Billing.PaymentMethods.Commands.ConfirmPaymentMethodSetup;
using Notrelix.Application.Features.Billing.PaymentMethods.Commands.RemovePaymentMethod;
using Notrelix.Application.Features.Billing.PaymentMethods.Commands.SetDefaultPaymentMethod;
using Notrelix.Application.Features.Billing.PaymentMethods.Commands.StartPaymentMethodSetup;
using Notrelix.Application.Features.Billing.PaymentMethods.Queries.ListPaymentMethods;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Billing.PaymentMethods;

/// <summary>
/// The payment method use cases over fakes of the provider and the store: what is stored (provider reference, brand, last
/// four digits, expiry), which refusals are named, and what is repeated safely. No request reaches a provider or a database.
/// </summary>
public class PaymentMethodHandlerTests
{
    private static readonly Guid Account = Guid.NewGuid();
    private static readonly Guid Workspace = Guid.NewGuid();
    private static readonly Guid User = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private const string CustomerId = "cus_test_1";
    private const string SetupId = "cs_test_a1B2c3";

    private sealed class FixedClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => Now;
    }

    private readonly Mock<IPaymentMethodProvider> _provider = new();
    private readonly Mock<IPaymentMethodStore> _store = new();
    private readonly Mock<IBillingCustomerStore> _customers = new();
    private readonly Mock<ICurrentRequestContext> _context = new();

    public PaymentMethodHandlerTests()
    {
        _context.Setup(c => c.RequireAccountId()).Returns(Account);
        _context.SetupGet(c => c.UserId).Returns(User);
        _customers.Setup(c => c.FindAsync(Account, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BillingCustomerLookup(true, CustomerId));
        _provider.Setup(p => p.SetDefaultAsync(It.IsAny<SetProviderDefaultMethod>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BillingProviderResult<ProviderDone>.Success(ProviderDone.Instance));
        _provider.Setup(p => p.DetachAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BillingProviderResult<ProviderDone>.Success(ProviderDone.Instance));
    }

    private static ProviderCard Visa => new("pm_test_visa4821", "visa", "4821", 8, 2028);

    private ConfirmPaymentMethodSetupCommandHandler Confirm() =>
        new(_customers.Object, _provider.Object, _store.Object, ProviderDefault(), _context.Object, new FixedClock());

    private ProviderDefaultPaymentMethod ProviderDefault() => new(_customers.Object, _store.Object, _provider.Object);

    private SetDefaultPaymentMethodCommandHandler SetDefault() => new(_store.Object, ProviderDefault(), _context.Object, new FixedClock());

    private void ProviderDefaultFails(string code, bool retryable) =>
        _provider.Setup(p => p.SetDefaultAsync(It.IsAny<SetProviderDefaultMethod>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BillingProviderResult<ProviderDone>.Failure(code, retryable));

    private void ProviderReturnsSetup(ProviderSetupOutcome outcome) =>
        _provider.Setup(p => p.ReadSetupAsync(SetupId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BillingProviderResult<ProviderSetupOutcome>.Success(outcome));

    private void StoreListsOne(bool isDefault = true) =>
        _store.Setup(s => s.ListAsync(Account, Workspace, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StoredPaymentMethod(Guid.NewGuid(), "visa", "4821", 8, 2028, isDefault, null, 1)]);

    [Fact]
    public async Task ACompletedSetup_StoresOnlyTheSafeFacts_AndMakesTheFirstCardTheProviderDefault()
    {
        ProviderReturnsSetup(new ProviderSetupOutcome(CustomerId, true, Visa));
        _store.Setup(s => s.RecordAsync(Account, Workspace, User, Visa, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordedPaymentMethod(Guid.NewGuid(), Created: true, IsDefault: true));
        StoreListsOne();

        var result = await Confirm().Handle(new ConfirmPaymentMethodSetupCommand(Workspace, SetupId), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Data!.Items.Should().ContainSingle().Which.Should().Match<PaymentMethodDto>(m =>
            m.Brand == "visa" && m.Last4 == "4821" && m.ExpiryMonth == 8 && m.ExpiryYear == 2028 && m.IsDefault && m.Warning == "None");
        _provider.Verify(p => p.SetDefaultAsync(
            It.Is<SetProviderDefaultMethod>(d => d.ProviderCustomerId == CustomerId && d.MethodId == Visa.MethodId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConfirmingTheSameSetupAgain_StoresNothingNew_AndTellsTheProviderTheDefaultAgain()
    {
        ProviderReturnsSetup(new ProviderSetupOutcome(CustomerId, true, Visa));
        _store.Setup(s => s.RecordAsync(Account, Workspace, User, Visa, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordedPaymentMethod(Guid.NewGuid(), Created: false, IsDefault: true));
        StoreListsOne();

        var result = await Confirm().Handle(new ConfirmPaymentMethodSetupCommand(Workspace, SetupId), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        _provider.Verify(p => p.SetDefaultAsync(It.IsAny<SetProviderDefaultMethod>(), It.IsAny<CancellationToken>()), Times.Once,
            "a card the provider's own event stored first still becomes what the provider charges");
    }

    [Fact]
    public async Task ACardThatIsNotTheDefault_IsStored_WithoutTouchingTheProviderDefault()
    {
        ProviderReturnsSetup(new ProviderSetupOutcome(CustomerId, true, Visa));
        _store.Setup(s => s.RecordAsync(Account, Workspace, User, Visa, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordedPaymentMethod(Guid.NewGuid(), Created: true, IsDefault: false));
        StoreListsOne(isDefault: false);

        var result = await Confirm().Handle(new ConfirmPaymentMethodSetupCommand(Workspace, SetupId), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        _provider.Verify(p => p.SetDefaultAsync(It.IsAny<SetProviderDefaultMethod>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ASetupOfAnotherCustomer_IsNotFound_AndNothingIsStored()
    {
        ProviderReturnsSetup(new ProviderSetupOutcome("cus_someone_else", true, Visa));

        var result = await Confirm().Handle(new ConfirmPaymentMethodSetupCommand(Workspace, SetupId), CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.TypedErrors.Single().Type.Should().Be(ApplicationErrorType.NotFound);
        _store.Verify(s => s.RecordAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ProviderCard>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnAccountWithoutAProviderCustomer_CannotConfirmAnything()
    {
        _customers.Setup(c => c.FindAsync(Account, It.IsAny<CancellationToken>())).ReturnsAsync(new BillingCustomerLookup(true, null));

        var result = await Confirm().Handle(new ConfirmPaymentMethodSetupCommand(Workspace, SetupId), CancellationToken.None);

        result.TypedErrors.Single().Type.Should().Be(ApplicationErrorType.NotFound);
        _provider.Verify(p => p.ReadSetupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ASetupThatDidNotComplete_StoresNothing()
    {
        ProviderReturnsSetup(new ProviderSetupOutcome(CustomerId, false, null));

        var result = await Confirm().Handle(new ConfirmPaymentMethodSetupCommand(Workspace, SetupId), CancellationToken.None);

        result.TypedErrors.Single().Code.Should().Be("billing.payment-methods.setup-incomplete");
        _store.Verify(s => s.RecordAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ProviderCard>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WhenTheProviderCannotMakeTheNewCardTheDefault_TheConfirmationThrows_SoTheStoredCardIsRolledBack()
    {
        ProviderReturnsSetup(new ProviderSetupOutcome(CustomerId, true, Visa));
        _store.Setup(s => s.RecordAsync(Account, Workspace, User, Visa, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordedPaymentMethod(Guid.NewGuid(), true, true));
        ProviderDefaultFails(BillingProviderErrors.Unavailable, retryable: true);

        var act = () => Confirm().Handle(new ConfirmPaymentMethodSetupCommand(Workspace, SetupId), CancellationToken.None);

        (await act.Should().ThrowAsync<TooManyRequestsException>()).Which.RuleCode.Should().Be("billing.payments.unavailable");
    }

    [Fact]
    public async Task StartingASetup_ReturnsTheProvidersHostedAddress_AndSendsNoCardData()
    {
        var customers = new Mock<IBillingCustomerProvisioning>();
        customers.Setup(c => c.EnsureAsync(Account, It.IsAny<CancellationToken>())).ReturnsAsync(new BillingCustomerRef(Account, CustomerId));
        _provider.Setup(p => p.CreateSetupSessionAsync(It.IsAny<CreateProviderSetupSession>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BillingProviderResult<ProviderSetupSession>.Success(new ProviderSetupSession("https://checkout.stripe.com/c/pay/cs_test_x")));

        var result = await new StartPaymentMethodSetupCommandHandler(customers.Object, _provider.Object, _context.Object)
            .Handle(new StartPaymentMethodSetupCommand(Workspace), CancellationToken.None);

        result.Data!.Url.Should().StartWith("https://checkout.stripe.com/");
        _provider.Verify(p => p.CreateSetupSessionAsync(
            It.Is<CreateProviderSetupSession>(r => r.ProviderCustomerId == CustomerId && r.ReturnPath == $"/workspaces/{Workspace:D}/billing"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WithoutAConfiguredProvider_StartingASetupIsRefusedWithANamedRule()
    {
        var customers = new Mock<IBillingCustomerProvisioning>();
        customers.Setup(c => c.EnsureAsync(Account, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BillingProviderException(BillingProviderErrors.NotConfigured, retryable: false));

        var result = await new StartPaymentMethodSetupCommandHandler(customers.Object, _provider.Object, _context.Object)
            .Handle(new StartPaymentMethodSetupCommand(Workspace), CancellationToken.None);

        result.TypedErrors.Single().Code.Should().Be("billing.payments.not-configured");
    }

    [Fact]
    public async Task TheList_MarksAnExpiringCard_AndADeclinedOne()
    {
        _store.Setup(s => s.ListAsync(Account, Workspace, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new StoredPaymentMethod(Guid.NewGuid(), "visa", "4821", 1, 2027, true, null, 2),
            new StoredPaymentMethod(Guid.NewGuid(), "mastercard", "4444", 8, 2028, false, Now, 1),
        ]);

        var result = await List(AccessDecision.Allow()).Handle(new ListPaymentMethodsQuery(Workspace), CancellationToken.None);

        result.Data!.Items.Select(i => i.Warning).Should().Equal("ExpiringSoon", "Declined");
        result.Data.CanManage.Should().BeTrue();
    }

    [Fact]
    public async Task TheList_SaysWhoMayOnlyRead()
    {
        StoreListsOne();

        var result = await List(AccessDecision.Deny(AccessDecisionKind.Forbidden, "no")).Handle(new ListPaymentMethodsQuery(Workspace), CancellationToken.None);

        result.Data!.Items.Should().ContainSingle();
        result.Data.CanManage.Should().BeFalse();
    }

    // The access decision is asked for the add command, so the page offers exactly what the pipeline would let through.
    private ListPaymentMethodsQueryHandler List(AccessDecision decision)
    {
        var execution = new Mock<IExecutionContextReader>();
        execution.SetupGet(e => e.Snapshot).Returns(new ExecutionContextSnapshot(
            User, Account, Workspace, null, ApplicationPrincipalKind.Authenticated, ApplicationScopeKind.Workspace, "test"));
        var policy = new Mock<IAccessPolicyEvaluator>();
        policy.Setup(p => p.Evaluate(
                It.Is<RequestDescriptor>(d => d.RequestType == typeof(StartPaymentMethodSetupCommand)),
                It.IsAny<ExecutionContextSnapshot>(), It.IsAny<AccessFacts>(), It.Is<StartPaymentMethodSetupCommand>(c => c.WorkspaceId == Workspace)))
            .Returns(decision);
        return new ListPaymentMethodsQueryHandler(
            _store.Object, _context.Object, new FixedClock(), execution.Object,
            RequestDescriptorRegistry.Create(typeof(StartPaymentMethodSetupCommand).Assembly), new Mock<IAccessFactsProvider>().Object, policy.Object);
    }

    [Fact]
    public void ChangingACard_NeedsManageBilling_AndReadingNeedsOnlyViewBilling()
    {
        var id = Guid.NewGuid();
        new IRequirePermission[]
        {
            new StartPaymentMethodSetupCommand(Workspace),
            new ConfirmPaymentMethodSetupCommand(Workspace, SetupId),
            new SetDefaultPaymentMethodCommand(Workspace, id, null),
            new RemovePaymentMethodCommand(Workspace, id),
        }.Should().OnlyContain(c => c.Action == PermissionAction.ManageBilling);
        new ListPaymentMethodsQuery(Workspace).Action.Should().Be(PermissionAction.ViewBilling);
    }

    [Fact]
    public void AHostedAddress_IsNeverKeptAsAnIdempotencyAnswer()
    {
        typeof(StartPaymentMethodSetupCommand).Should().NotImplement<IIdempotentRequest>("a stored answer could be replayed to another person");
        typeof(ConfirmPaymentMethodSetupCommand).Should().NotImplement<IIdempotentRequest>("a stored failure would answer every retry");
    }

    [Theory]
    [InlineData(PaymentMethodDefaultOutcome.NotFound, ApplicationErrorType.NotFound)]
    [InlineData(PaymentMethodDefaultOutcome.Conflict, ApplicationErrorType.Conflict)]
    public async Task ChangingTheDefault_NamesNotFoundAndAStaleVersion_AndTouchesNoProvider(PaymentMethodDefaultOutcome outcome, ApplicationErrorType type)
    {
        var id = Guid.NewGuid();
        _store.Setup(s => s.SetDefaultAsync(Account, Workspace, User, id, 3, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentMethodDefaultResult(outcome, null));

        var result = await SetDefault()
            .Handle(new SetDefaultPaymentMethodCommand(Workspace, id, 3), CancellationToken.None);

        result.TypedErrors.Single().Type.Should().Be(type);
        _provider.Verify(p => p.SetDefaultAsync(It.IsAny<SetProviderDefaultMethod>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(PaymentMethodDefaultOutcome.Set)]
    [InlineData(PaymentMethodDefaultOutcome.AlreadyDefault)]
    public async Task ChangingTheDefault_SetsItAtTheProvider_EvenWhenItWasAlreadyTheDefault(PaymentMethodDefaultOutcome outcome)
    {
        var id = Guid.NewGuid();
        _store.Setup(s => s.SetDefaultAsync(Account, Workspace, User, id, null, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentMethodDefaultResult(outcome, "pm_test_two"));

        var result = await SetDefault()
            .Handle(new SetDefaultPaymentMethodCommand(Workspace, id, null), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        _provider.Verify(p => p.SetDefaultAsync(
            It.Is<SetProviderDefaultMethod>(d => d.MethodId == "pm_test_two" && d.ProviderCustomerId == CustomerId && d.ProviderSubscriptionId == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ChangingTheDefault_AlsoNamesTheSubscriptionTheProviderCharges()
    {
        var id = Guid.NewGuid();
        _store.Setup(s => s.SetDefaultAsync(Account, Workspace, User, id, null, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentMethodDefaultResult(PaymentMethodDefaultOutcome.Set, "pm_test_two"));
        _store.Setup(s => s.FindChargedSubscriptionAsync(Account, It.IsAny<CancellationToken>())).ReturnsAsync("sub_test_1");

        await SetDefault().Handle(new SetDefaultPaymentMethodCommand(Workspace, id, null), CancellationToken.None);

        _provider.Verify(p => p.SetDefaultAsync(
            new SetProviderDefaultMethod(CustomerId, "sub_test_1", "pm_test_two"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ADefaultTheProviderRefuses_Throws_SoTheLocalChangeIsRolledBack()
    {
        var id = Guid.NewGuid();
        _store.Setup(s => s.SetDefaultAsync(Account, Workspace, User, id, null, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentMethodDefaultResult(PaymentMethodDefaultOutcome.Set, "pm_test_two"));
        ProviderDefaultFails(BillingProviderErrors.Rejected, retryable: false);

        var act = () => SetDefault().Handle(new SetDefaultPaymentMethodCommand(Workspace, id, null), CancellationToken.None);

        await act.Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>();
    }

    private RemovePaymentMethodCommandHandler Remove() =>
        new(_store.Object, ProviderDefault(), _provider.Object, _context.Object, new FixedClock());

    [Fact]
    public async Task RemovingTheOnlyCardOfAPaidPlan_IsRefused_AndNothingIsDetached()
    {
        var id = Guid.NewGuid();
        _store.Setup(s => s.RemoveAsync(Account, Workspace, User, id, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentMethodRemoveResult(PaymentMethodRemoveOutcome.LastPaid, null, null));

        var result = await Remove().Handle(new RemovePaymentMethodCommand(Workspace, id), CancellationToken.None);

        result.TypedErrors.Single().Code.Should().Be("billing.payment-methods.last-paid");
        _provider.Verify(p => p.DetachAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RemovingTheDefault_DetachesItAtTheProvider_AndHandsTheDefaultToTheNextCard()
    {
        var id = Guid.NewGuid();
        _store.Setup(s => s.RemoveAsync(Account, Workspace, User, id, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentMethodRemoveResult(PaymentMethodRemoveOutcome.Removed, "pm_test_old", "pm_test_next"));
        var order = new List<string>();
        _provider.Setup(p => p.SetDefaultAsync(It.IsAny<SetProviderDefaultMethod>(), It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("default")).ReturnsAsync(BillingProviderResult<ProviderDone>.Success(ProviderDone.Instance));
        _provider.Setup(p => p.DetachAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => order.Add("detach")).ReturnsAsync(BillingProviderResult<ProviderDone>.Success(ProviderDone.Instance));

        var result = await Remove().Handle(new RemovePaymentMethodCommand(Workspace, id), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        _provider.Verify(p => p.DetachAsync("pm_test_old", It.IsAny<CancellationToken>()), Times.Once);
        _provider.Verify(p => p.SetDefaultAsync(It.Is<SetProviderDefaultMethod>(d => d.MethodId == "pm_test_next"), It.IsAny<CancellationToken>()), Times.Once);
        order.Should().Equal(["default", "detach"], "the provider always has a card to charge");
    }

    [Fact]
    public async Task ARemovalTheProviderCannotDoNow_Throws_SoTheCardStaysListed()
    {
        var id = Guid.NewGuid();
        _store.Setup(s => s.RemoveAsync(Account, Workspace, User, id, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentMethodRemoveResult(PaymentMethodRemoveOutcome.Removed, "pm_test_old", null));
        _provider.Setup(p => p.DetachAsync("pm_test_old", It.IsAny<CancellationToken>()))
            .ReturnsAsync(BillingProviderResult<ProviderDone>.Failure(BillingProviderErrors.Unavailable, retryable: true));

        var act = () => Remove().Handle(new RemovePaymentMethodCommand(Workspace, id), CancellationToken.None);

        await act.Should().ThrowAsync<TooManyRequestsException>();
    }

    [Fact]
    public async Task ARepeatedRemoval_RepeatsTheDetach_SoAFailedDetachCanBeRetried()
    {
        var id = Guid.NewGuid();
        _store.Setup(s => s.RemoveAsync(Account, Workspace, User, id, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentMethodRemoveResult(PaymentMethodRemoveOutcome.AlreadyRemoved, "pm_test_old", null));

        var result = await Remove().Handle(new RemovePaymentMethodCommand(Workspace, id), CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        _provider.Verify(p => p.DetachAsync("pm_test_old", It.IsAny<CancellationToken>()), Times.Once);
    }
}
