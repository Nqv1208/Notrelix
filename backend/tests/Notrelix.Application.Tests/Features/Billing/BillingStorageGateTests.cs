using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Entitlements.Services;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Public;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Application.Tests.Features.Billing;

/// <summary>What an account may still store, decided on exact bytes, and never "yes" when Billing cannot decide.</summary>
public class BillingStorageGateTests
{
    private const long Gb = 1024L * 1024 * 1024;
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();

    private readonly Mock<IBillingDbContext> _context = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly Mock<IBillingUsageReader> _usage = new(MockBehavior.Strict);
    private readonly List<string> _calls = [];

    public BillingStorageGateTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _context.Setup(c => c.Subscriptions).Returns(TestBillingDbSet.Create(new List<Subscription>()).Object);
        _context.Setup(c => c.Plans).Returns(TestBillingDbSet.Create(TestBaselinePlans.All()).Object);
        Granted();
        _usage.Setup(u => u.LockStorageAdmissionAsync(AccountId, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("lock")).Returns(Task.CompletedTask);
        Stored(0);
    }

    private BillingStorageGate Gate() => new(
        new BillingLimitResolver(
            _context.Object, _clock.Object,
            new BillingPlanResolver(_context.Object, _clock.Object, new BillingPlanCatalogReader(_context.Object))),
        _usage.Object);

    private void Granted(params Entitlement[] grants) =>
        _context.Setup(c => c.Entitlements).Returns(TestBillingDbSet.Create(grants.ToList()).Object);

    private void Stored(long bytes) =>
        _usage.Setup(u => u.GetStorageBytesAsync(AccountId, WorkspaceId, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("count")).ReturnsAsync(bytes);

    private Task<BillingDecision> Reserve(long bytes) => Gate().ReserveAsync(AccountId, WorkspaceId, bytes, CancellationToken.None);

    private Task<BillingDecision> Preview(long bytes) => Gate().PreviewAsync(AccountId, WorkspaceId, bytes, CancellationToken.None);

    // The Free plan of the catalog stores 2 GB.
    [Theory]
    [InlineData(0, 2 * Gb, true)]
    [InlineData(0, (2 * Gb) + 1, false)]
    [InlineData((2 * Gb) - 100, 100, true)]
    [InlineData((2 * Gb) - 100, 101, false)]
    [InlineData(2 * Gb, 1, false)]
    [InlineData(9 * Gb, 1, false)]
    public async Task ThePlansGigabytes_AreCountedInExactBytes(long stored, long file, bool allowed)
    {
        Stored(stored);

        foreach (var decision in new[] { await Preview(file), await Reserve(file) })
        {
            decision.IsAllowed.Should().Be(allowed);
            decision.Refusal.Should().Be(allowed ? null : BillingRefusal.LimitReached);
        }
    }

    [Fact]
    public async Task TheAccountIsLockedBeforeItIsCounted_AndAnEarlyAnswerTakesNoLock()
    {
        await Preview(1);
        _calls.Should().Equal("count");

        _calls.Clear();
        await Reserve(1);
        _calls.Should().Equal("lock", "count");
    }

    [Fact]
    public async Task UnlimitedStorage_IsNeitherCountedNorLocked()
    {
        Granted(Entitlement.Create(
            AccountId, FeatureCode.Create(BillingCapabilityCode.StorageGb), 0, EntitlementSource.Manual, Now, isUnlimited: true));
        Stored(5000 * Gb);

        (await Reserve(50 * Gb)).IsAllowed.Should().BeTrue();

        _calls.Should().BeEmpty();
    }

    [Fact]
    public async Task AGrantReplacesThePlansNumber()
    {
        Granted(Entitlement.Create(AccountId, FeatureCode.Create(BillingCapabilityCode.StorageGb), 5, EntitlementSource.Manual, Now));
        Stored(4 * Gb);

        (await Reserve(Gb)).IsAllowed.Should().BeTrue();
        (await Reserve(Gb + 1)).Refusal.Should().Be(BillingRefusal.LimitReached);
    }

    [Fact]
    public async Task AGrantOfZero_IsStorageThePlanDoesNotInclude()
    {
        Granted(Entitlement.Create(AccountId, FeatureCode.Create(BillingCapabilityCode.StorageGb), 0, EntitlementSource.Manual, Now));

        (await Reserve(1)).Refusal.Should().Be(BillingRefusal.NotIncluded);
    }

    [Theory]
    [InlineData("the account lock")]
    [InlineData("the byte count")]
    [InlineData("the granted limits")]
    [InlineData("the plan catalog")]
    public async Task WhenAReadFails_NothingIsAdmitted_AndTheAnswerIsRetryable(string broken)
    {
        var fault = new TimeoutException("the database did not answer");
        switch (broken)
        {
            case "the account lock":
                _usage.Setup(u => u.LockStorageAdmissionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(fault);
                break;
            case "the byte count":
                _usage.Setup(u => u.GetStorageBytesAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ThrowsAsync(fault);
                break;
            case "the granted limits":
                _context.Setup(c => c.Entitlements).Throws(fault);
                break;
            case "the plan catalog":
                _context.Setup(c => c.Plans).Throws(fault);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(broken));
        }

        var act = () => Reserve(1);

        (await act.Should().ThrowAsync<BillingUnavailableException>()).Which.InnerException.Should().BeSameAs(fault);
    }
}
