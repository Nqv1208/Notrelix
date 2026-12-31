using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Automation.Public.RuleSlots;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Entitlements.Services;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.PreviewSubscriptionEnd;
using Notrelix.Application.Features.Integrations.Public.ConnectionNames;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;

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
    private readonly Mock<IAccountWorkspaceFacts> _workspaces = new();
    private readonly Mock<IWorkspaceMemberFacts> _memberships = new();
    private readonly Mock<IAccountSeatOrderFacts> _seats = new();
    private readonly Mock<IActorLookupService> _people = new();
    private readonly Mock<IAccountRuleSlotFacts> _rules = new();
    private readonly Mock<IWorkspaceConnectionNames> _connections = new();
    private static readonly Guid UserId = Guid.CreateVersion7();

    public PreviewSubscriptionEndQueryHandlerTests()
    {
        _workspaces.Setup(w => w.ListAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _memberships.Setup(m => m.ListActiveMembershipsAsync(AccountId, UserId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _seats.Setup(s => s.ListAsync(AccountId, WorkspaceId, It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _people.Setup(p => p.FindManyAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _rules.Setup(r => r.ListAsync(AccountId, WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _connections.Setup(c => c.ListAsync(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    private async Task<SubscriptionEndPreviewDto> PreviewAsync(
        int members = 1, int guests = 0, int workspaces = 1, int rules = 0, long storageBytes = 0)
    {
        _context.Setup(c => c.Subscriptions).Returns(TestBillingDbSet.Create(_subscriptions).Object);
        _context.Setup(c => c.Plans).Returns(TestBillingDbSet.Create(TestBaselinePlans.All()).Object);
        _context.Setup(c => c.Entitlements).Returns(TestBillingDbSet.Create(_grants).Object);
        _context.Setup(c => c.FeatureUsageLedger)
            .Returns(TestBillingDbSet.Create(new List<Notrelix.Domain.Billing.Usage.FeatureUsageLedger>()).Object);
        _usage.Setup(u => u.GetCapacityUsedAsync(
                AccountId, WorkspaceId, BillingCapabilityCode.AutomationRule, It.IsAny<CancellationToken>()))
            .ReturnsAsync(rules);
        if (rules > 0)
            _rules.Setup(r => r.ListAsync(AccountId, WorkspaceId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Enumerable.Range(1, rules).Select(i => (string?)$"rule {i}").ToList());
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
        request.Setup(r => r.UserId).Returns(UserId);
        var catalog = new BillingPlanCatalogReader(_context.Object);
        var plans = new BillingPlanResolver(_context.Object, clock.Object, catalog);
        var limits = new BillingLimitResolver(_context.Object, clock.Object, plans);
        return new PreviewSubscriptionEndQueryHandler(
            plans, catalog, limits, new BillingCapabilityFactsProvider(_context.Object, _usage.Object, limits),
            _usage.Object,
            new SubscriptionEndItemsReader(
                _workspaces.Object, _memberships.Object, _seats.Object, _people.Object, _rules.Object, _connections.Object,
                request.Object),
            _rules.Object, request.Object, clock.Object, new Mock<IBillingSubscriptionProvider>().Object);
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
            preview.Effects.Select(e => e with { Items = null }));
    }

    private static (IReadOnlyList<string> Names, int More, int Hidden) Items(SubscriptionEndPreviewDto preview, string code)
    {
        var items = preview.Effects.Single(e => e.Code == code).Items!;
        return (items.Names, items.More, items.Hidden);
    }

    [Fact]
    public async Task The_rules_added_after_the_limit_was_full_are_named_and_an_unreadable_one_is_only_counted()
    {
        On(SubscriptionTier.Pro, TestBaselinePlans.ProId);
        // Eight rules, oldest first; Free holds five. The seventh belongs to a workspace the caller does not own.
        _rules.Setup(r => r.ListAsync(AccountId, WorkspaceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(["one", "two", "three", "four", "five", "six", null, "eight"]);

        var (names, more, hidden) = Items(await PreviewAsync(), BillingCapabilityCode.AutomationRule);

        Assert.Equal(["six", "eight"], names);
        Assert.Equal((0, 1), (more, hidden));
    }

    [Fact]
    public async Task A_long_list_is_cut_at_ten_names_and_says_how_many_more()
    {
        On(SubscriptionTier.Pro, TestBaselinePlans.ProId);
        _rules.Setup(r => r.ListAsync(AccountId, WorkspaceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Enumerable.Range(1, 18).Select(i => (string?)$"rule {i}").ToList());

        var (names, more, hidden) = Items(await PreviewAsync(), BillingCapabilityCode.AutomationRule);

        Assert.Equal(Enumerable.Range(6, 10).Select(i => $"rule {i}"), names);
        Assert.Equal((3, 0), (more, hidden));
    }

    [Fact]
    public async Task Only_workspaces_the_caller_belongs_to_are_named_newest_beyond_the_limit()
    {
        On(SubscriptionTier.Pro, TestBaselinePlans.ProId);
        var (first, mine, other) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        _workspaces.Setup(w => w.ListAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new AccountWorkspaceFact(other, "Secret", "s", "Active", Now.AddDays(-1)),
            new AccountWorkspaceFact(first, "First", "f", "Active", Now.AddDays(-3)),
            new AccountWorkspaceFact(mine, "Mine", "m", "Active", Now.AddDays(-2)),
        ]);
        _memberships.Setup(m => m.ListActiveMembershipsAsync(AccountId, UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([(first, true), (mine, false)]);

        var (names, more, hidden) = Items(await PreviewAsync(workspaces: 3), BillingCapabilityCode.WorkspaceCount);

        Assert.Equal(["Mine"], names);
        Assert.Equal((0, 1), (more, hidden));
    }

    [Fact]
    public async Task The_people_who_joined_after_the_seats_were_full_are_named_when_the_caller_may_see_them()
    {
        On(SubscriptionTier.Pro, TestBaselinePlans.ProId);
        var known = Guid.CreateVersion7();
        var order = Enumerable.Range(0, 10).Select(_ => (Guid?)Guid.CreateVersion7()).Concat([known, null]).ToList();
        _seats.Setup(s => s.ListAsync(AccountId, WorkspaceId, false, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        _people.Setup(p => p.FindManyAsync(It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { known })), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ActorSnapshot(known, "Lan", null)]);

        var (names, more, hidden) = Items(await PreviewAsync(members: 12), BillingCapabilityCode.MemberSeat);

        Assert.Equal(["Lan"], names);
        Assert.Equal((0, 1), (more, hidden));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Connections_are_named_only_to_the_owner_of_the_workspace(bool owner)
    {
        On(SubscriptionTier.Pro, TestBaselinePlans.ProId);
        _usage.Setup(u => u.CountConnectionsAsync(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(4);
        _memberships.Setup(m => m.ListActiveMembershipsAsync(AccountId, UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([(WorkspaceId, owner)]);
        _connections.Setup(c => c.ListAsync(WorkspaceId, It.IsAny<CancellationToken>())).ReturnsAsync(["Slack", "GitHub", "Google", "Webhook"]);

        var (names, _, hidden) = Items(await PreviewAsync(), BillingCapabilityCode.ConnectionCount);

        Assert.Equal(owner ? ["Webhook"] : [], names);
        Assert.Equal(owner ? 0 : 1, hidden);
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

        string[] enterpriseOnly = [BillingCapabilityCode.CustomRoles, BillingCapabilityCode.Sso];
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
