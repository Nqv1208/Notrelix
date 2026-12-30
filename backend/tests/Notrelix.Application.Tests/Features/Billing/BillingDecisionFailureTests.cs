using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Entitlements.Services;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Public;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Tests.Features.Billing;

/// <summary>
/// BIL-030: when Billing cannot decide, nobody is admitted and nothing is granted. Every read a decision depends on is made to
/// fail here, one at a time, on the real gate and the real capability provider.
/// </summary>
public class BillingDecisionFailureTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();

    private readonly Mock<IBillingDbContext> _context = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly Mock<IBillingUsageReader> _usage = new();

    public BillingDecisionFailureTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _context.Setup(c => c.Subscriptions).Returns(TestBillingDbSet.Create(new List<Subscription>()).Object);
        _context.Setup(c => c.Entitlements).Returns(TestBillingDbSet.Create(new List<Entitlement>()).Object);
        _context.Setup(c => c.Plans).Returns(TestBillingDbSet.Create(TestBaselinePlans.All()).Object);
        _usage.Setup(u => u.GetAccountUsageAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BillingAccountUsage(1, 0, 0));
    }

    private BillingLimitResolver Limits() => new(
        _context.Object, _clock.Object,
        new BillingPlanResolver(_context.Object, _clock.Object, new BillingPlanCatalogReader(_context.Object)));

    private BillingCapabilityFactsProvider Facts() => new(_context.Object, _usage.Object, Limits());

    private BillingSeatGate Gate(IBillingCapabilityFacts? facts = null) => new(
        facts ?? Facts(), _usage.Object,
        new BillingOverdueReader(_context.Object, _clock.Object, Options.Create(new BillingPlanGraceOptions())));

    private Task<BillingDecision> Admit(IBillingCapabilityFacts? facts = null) =>
        Gate(facts).AdmitAsync(AccountId, WorkspaceId, UserId, asGuest: false, CancellationToken.None);

    [Fact]
    public async Task WithEveryReadWorking_ASeatIsAdmitted() => (await Admit()).IsAllowed.Should().BeTrue("the faults below are what changes the answer");

    [Theory]
    [InlineData("the account lock")]
    [InlineData("the seat lookup")]
    [InlineData("the usage count")]
    [InlineData("the subscriptions")]
    [InlineData("the granted limits")]
    [InlineData("the plan catalog")]
    public async Task WhenAReadFails_NobodyIsAdmitted_AndTheAnswerIsRetryable(string broken)
    {
        var fault = new TimeoutException("the database did not answer");
        switch (broken)
        {
            case "the account lock":
                _usage.Setup(u => u.LockSeatAdmissionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(fault);
                break;
            case "the seat lookup":
                _usage.Setup(u => u.HasSeatAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                    .ThrowsAsync(fault);
                break;
            case "the usage count":
                _usage.Setup(u => u.GetAccountUsageAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ThrowsAsync(fault);
                break;
            case "the subscriptions":
                _context.Setup(c => c.Subscriptions).Throws(fault);
                break;
            case "the granted limits":
                _context.Setup(c => c.Entitlements).Throws(fault);
                break;
            default:
                _context.Setup(c => c.Plans).Throws(fault);
                break;
        }

        Func<Task> act = () => Admit();

        (await act.Should().ThrowAsync<BillingUnavailableException>()).Which.InnerException.Should().BeSameAs(fault);
    }

    [Fact]
    public async Task WhenTheCatalogHoldsNoPlan_NobodyIsAdmitted()
    {
        _context.Setup(c => c.Plans).Returns(TestBillingDbSet.Create(new List<Plan>()).Object);

        Func<Task> act = () => Admit();

        await act.Should().ThrowAsync<BillingUnavailableException>();
    }

    [Fact]
    public async Task WhenBillingGivesNoAnswer_NobodyIsAdmitted()
    {
        Func<Task> act = () => Admit(Mock.Of<IBillingCapabilityFacts>());

        await act.Should().ThrowAsync<BillingUnavailableException>();
    }

    [Fact]
    public async Task ACancelledRequest_StaysACancellation()
    {
        _usage.Setup(u => u.GetAccountUsageAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException());

        Func<Task> act = () => Admit();

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ACapabilityReadThatFails_IsNeverAnAvailableCapability()
    {
        _usage.Setup(u => u.CountWorkspacesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());

        Func<Task> act = () => Facts().GetCapabilityAsync(AccountId, Guid.Empty, BillingCapabilityCode.WorkspaceCount, 1, CancellationToken.None);

        await act.Should().ThrowAsync<BillingUnavailableException>();
    }

    [Theory]
    [InlineData(BillingCapabilityCode.CustomRoles, 0, BillingRefusal.NotIncluded)]
    [InlineData(BillingCapabilityCode.MemberSeat, 10, BillingRefusal.LimitReached)]
    public async Task ARefusedCapability_SaysWhetherThePlanLacksItOrItIsUsedUp(string capability, int used, BillingRefusal expected)
    {
        _usage.Setup(u => u.GetAccountUsageAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BillingAccountUsage(used, 0, 0));
        _context.Setup(c => c.FeatureUsageLedger).Returns(TestBillingDbSet.Create(new List<Notrelix.Domain.Billing.Usage.FeatureUsageLedger>()).Object);

        var fact = await Facts().GetCapabilityAsync(AccountId, WorkspaceId, capability, 1, CancellationToken.None);

        fact!.WhyRefused().Should().Be(expected);
        fact.IsAvailable.Should().BeFalse();
    }

    [Theory]
    [InlineData(BillingRefusal.NotIncluded, "not_included")]
    [InlineData(BillingRefusal.LimitReached, "limit_reached")]
    [InlineData(BillingRefusal.PaymentOverdue, "on_hold")]
    public void EveryRefusal_HasOneStablePublicReason(BillingRefusal refusal, string reason)
    {
        BillingRefusalReasons.Of(refusal).Should().Be(reason);
        BillingRefusalReasons.Details(refusal).Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, object>("planReason", reason));
        Enum.GetValues<BillingRefusal>().Should().HaveCount(3, "a new refusal needs its own public reason and copy");
    }
}
