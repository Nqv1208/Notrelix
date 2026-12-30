using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Entitlements.Services;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.PreviewSubscriptionEnd;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Domain.Billing.Usage;

namespace Notrelix.Application.Tests.Features.Billing.Subscriptions;

/// <summary>What the end of a paid plan would mean, read before anybody asks for it (UC-BIL-R03, UC-BIL-I05).</summary>
public sealed class PreviewSubscriptionEndQueryHandlerTests
{
    private const long Gb = 1024L * 1024 * 1024;
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset PeriodEnd = Now.AddDays(20);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();

    private readonly Mock<IBillingDbContext> _context = new();
    private readonly Mock<IBillingUsageReader> _usage = new();
    private readonly List<Subscription> _subscriptions = [];
    private readonly List<Entitlement> _grants = [];
    private readonly List<FeatureUsageLedger> _ledger = [];

    private async Task<SubscriptionEndPreviewDto> PreviewAsync(
        int members = 1, int guests = 0, int workspaces = 1, int rules = 0, long storageBytes = 0)
    {
        _context.Setup(c => c.Subscriptions).Returns(TestBillingDbSet.Create(_subscriptions).Object);
        _context.Setup(c => c.Plans).Returns(TestBillingDbSet.Create(TestBaselinePlans.All()).Object);
        _context.Setup(c => c.Entitlements).Returns(TestBillingDbSet.Create(_grants).Object);
        if (rules > 0)
            _ledger.Add(FeatureUsageLedger.Create(
                AccountId, WorkspaceId, BillingCapabilityCode.AutomationRule, rules, Guid.CreateVersion7(), null, null, Now));
        _context.Setup(c => c.FeatureUsageLedger).Returns(TestBillingDbSet.Create(_ledger).Object);
        _usage.Setup(u => u.GetAccountUsageAsync(AccountId, WorkspaceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BillingAccountUsage(members, guests, storageBytes));
        _usage.Setup(u => u.GetStorageBytesAsync(AccountId, WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(storageBytes);
        _usage.Setup(u => u.CountWorkspacesAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(workspaces);

        var result = await Handler().Handle(new PreviewSubscriptionEndQuery(WorkspaceId), CancellationToken.None);

        _context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        return result.Data!;
    }

    private PreviewSubscriptionEndQueryHandler Handler()
    {
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(Now);
        var request = new Mock<ICurrentRequestContext>();
        request.Setup(r => r.RequireAccountId()).Returns(AccountId);
        var catalog = new BillingPlanCatalogReader(_context.Object);
        var plans = new BillingPlanResolver(_context.Object, clock.Object, catalog);
        var limits = new BillingLimitResolver(_context.Object, clock.Object, plans);
        return new PreviewSubscriptionEndQueryHandler(
            plans, catalog, limits, new BillingCapabilityFactsProvider(_context.Object, _usage.Object, limits),
            _usage.Object, request.Object, clock.Object);
    }

    private void On(SubscriptionTier tier, Guid planId) =>
        _subscriptions.Add(Subscription.Create(AccountId, planId, tier, Now.AddDays(-10), PeriodEnd, null, Now.AddDays(-10)));

    private void Grant(string code, int limit, DateTimeOffset? expiresAt) =>
        _grants.Add(Entitlement.Create(
            AccountId, FeatureCode.Create(code), limit, EntitlementSource.Manual, Now.AddDays(-5),
            EntitlementTargetScope.Account, null, expiresAt, false));

    [Fact]
    public async Task What_is_above_the_Free_limits_is_listed_with_how_much_is_over_and_the_day_it_counts()
    {
        On(SubscriptionTier.Pro, TestBaselinePlans.ProId);

        var preview = await PreviewAsync(members: 13, guests: 5, workspaces: 3, rules: 8, storageBytes: (3 * Gb) + (Gb / 2));

        Assert.Equal(("free", "Free", (DateTimeOffset?)PeriodEnd), (preview.PlanCode, preview.PlanName, preview.EndsAt));
        // Five guests are exactly what Free holds, so guests are not over.
        Assert.Equal(
            [
                new SubscriptionEndEffectDto(BillingCapabilityCode.AutomationRule, true, 5, 8, 3),
                new SubscriptionEndEffectDto(BillingCapabilityCode.MemberSeat, true, 10, 13, 3),
                new SubscriptionEndEffectDto(BillingCapabilityCode.StorageGb, true, 2, 3.5m, 1.5m),
                new SubscriptionEndEffectDto(BillingCapabilityCode.WorkspaceCount, true, 1, 3, 2),
            ],
            preview.Effects);
    }

    [Fact]
    public async Task An_account_that_fits_the_Free_plan_has_nothing_listed()
    {
        On(SubscriptionTier.Pro, TestBaselinePlans.ProId);

        var preview = await PreviewAsync(members: 10, guests: 5, workspaces: 1, rules: 5, storageBytes: 2 * Gb);

        Assert.Empty(preview.Effects);
        Assert.Equal(PeriodEnd, preview.EndsAt);
    }

    [Fact]
    public async Task A_capability_the_Free_plan_does_not_have_is_listed_as_not_included()
    {
        On(SubscriptionTier.Enterprise, TestBaselinePlans.EnterpriseId);

        var preview = await PreviewAsync();

        string[] enterpriseOnly = [BillingCapabilityCode.CustomRoles, BillingCapabilityCode.Sso, BillingCapabilityCode.Scim];
        Assert.Equal(enterpriseOnly.Select(code => new SubscriptionEndEffectDto(code, false, null, 0, null)), preview.Effects);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(21, false)]
    [InlineData(19, true)]
    public async Task A_grant_counts_only_when_it_is_still_running_on_the_day_the_plan_ends(int? expiresInDays, bool over)
    {
        On(SubscriptionTier.Pro, TestBaselinePlans.ProId);
        Grant(BillingCapabilityCode.MemberSeat, 50, expiresInDays is { } days ? Now.AddDays(days) : null);

        var preview = await PreviewAsync(members: 13);

        Assert.Equal(over, preview.Effects.Any(e => e.Code == BillingCapabilityCode.MemberSeat));
    }

    [Fact]
    public async Task An_account_on_Free_has_no_day_on_which_a_paid_plan_ends()
    {
        Assert.Null((await PreviewAsync()).EndsAt);
        On(SubscriptionTier.Free, TestBaselinePlans.FreeId);
        Assert.Null((await PreviewAsync()).EndsAt);
    }

    [Fact]
    public async Task Usage_that_cannot_be_read_is_never_shown_as_nothing_over()
    {
        On(SubscriptionTier.Pro, TestBaselinePlans.ProId);
        await PreviewAsync();
        _usage.Setup(u => u.CountWorkspacesAsync(AccountId, It.IsAny<CancellationToken>())).ThrowsAsync(new TimeoutException());

        await Assert.ThrowsAsync<BillingUnavailableException>(
            () => Handler().Handle(new PreviewSubscriptionEndQuery(WorkspaceId), CancellationToken.None));
    }
}
