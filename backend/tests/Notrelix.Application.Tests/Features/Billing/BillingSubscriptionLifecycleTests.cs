using System.Reflection;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Lifecycle;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.GetWorkspaceBillingSubscription;
using Notrelix.Application.Features.Billing.Trials;
using Notrelix.Application.Features.Billing.Trials.Commands.StartBillingTrial;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Subscriptions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Notrelix.Application.Tests.Features.Billing;

public class BillingSubscriptionLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();

    private readonly Mock<IBillingDbContext> _context = new();
    private readonly Mock<ICurrentRequestContext> _requestContext = new();
    private readonly Mock<IDateTimeProvider> _clock = new();
    private readonly List<Subscription> _subscriptions = [];
    private readonly List<Plan> _plans = TestBaselinePlans.All();

    public BillingSubscriptionLifecycleTests()
    {
        _clock.Setup(c => c.UtcNow).Returns(Now);
        _requestContext.Setup(c => c.RequireAccountId()).Returns(AccountId);
        _requestContext.Setup(c => c.UserId).Returns(UserId);
        _context.Setup(c => c.Subscriptions).Returns(TestBillingDbSet.Create(_subscriptions).Object);
        _context.Setup(c => c.Plans).Returns(TestBillingDbSet.Create(_plans).Object);
    }

    private BillingPlanCatalogReader Catalog() => new(_context.Object);

    private BillingPlanResolver Resolver() => new(_context.Object, _clock.Object, Catalog());

    private GetWorkspaceBillingSubscriptionQueryHandler Query() => new(Resolver(), Catalog(), _context.Object, _requestContext.Object);

    private static Subscription Make(
        SubscriptionStatus status, SubscriptionTier tier, Guid planId, DateTimeOffset start, DateTimeOffset end, string[]? trialed = null)
    {
        var sub = Subscription.Create(AccountId, planId, tier, start, end, null, start);
        typeof(Subscription).GetProperty(nameof(Subscription.Status))!.GetSetMethod(nonPublic: true)!.Invoke(sub, [status]);
        typeof(Subscription).GetProperty(nameof(Subscription.TrialedPlanFamilies))!.GetSetMethod(nonPublic: true)!.Invoke(sub, [trialed ?? []]);
        return sub;
    }

    private static BillingLifecycleSnapshot Snapshot(
        SubscriptionStatus status, SubscriptionTier tier, DateTimeOffset end, bool cancel = false, bool provider = false, bool account = true) =>
        new(status, tier, end, cancel, provider, account);

    // ── The policy ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData(SubscriptionStatus.Trialing, SubscriptionTier.Pro, BillingLifecycleAction.EndTrial)]
    [InlineData(SubscriptionStatus.Active, SubscriptionTier.Free, BillingLifecycleAction.Renew)]
    [InlineData(SubscriptionStatus.Active, SubscriptionTier.Pro, BillingLifecycleAction.Expire)]
    [InlineData(SubscriptionStatus.Active, SubscriptionTier.Enterprise, BillingLifecycleAction.Expire)]
    [InlineData(SubscriptionStatus.PastDue, SubscriptionTier.Pro, BillingLifecycleAction.None)]
    [InlineData(SubscriptionStatus.Unpaid, SubscriptionTier.Pro, BillingLifecycleAction.None)]
    [InlineData(SubscriptionStatus.Incomplete, SubscriptionTier.Pro, BillingLifecycleAction.None)]
    [InlineData(SubscriptionStatus.Canceled, SubscriptionTier.Pro, BillingLifecycleAction.None)]
    [InlineData(SubscriptionStatus.Expired, SubscriptionTier.Pro, BillingLifecycleAction.None)]
    public void An_ended_period_is_decided_by_status_and_tier(SubscriptionStatus status, SubscriptionTier tier, BillingLifecycleAction expected) =>
        Assert.Equal(expected, BillingLifecycleDecider.Decide(Snapshot(status, tier, Now), Now));

    [Fact]
    public void A_period_that_has_not_ended_is_left_alone() =>
        Assert.Equal(BillingLifecycleAction.None,
            BillingLifecycleDecider.Decide(Snapshot(SubscriptionStatus.Trialing, SubscriptionTier.Pro, Now.AddSeconds(1)), Now));

    [Fact]
    public void A_provider_owned_subscription_is_never_moved_by_the_worker()
    {
        foreach (var status in new[] { SubscriptionStatus.Trialing, SubscriptionStatus.Active })
            Assert.Equal(BillingLifecycleAction.None,
                BillingLifecycleDecider.Decide(Snapshot(status, SubscriptionTier.Pro, Now.AddDays(-9), provider: true), Now));
    }

    [Fact]
    public void A_scheduled_cancellation_and_a_workspace_row_are_not_this_policy()
    {
        Assert.Equal(BillingLifecycleAction.None,
            BillingLifecycleDecider.Decide(Snapshot(SubscriptionStatus.Active, SubscriptionTier.Pro, Now, cancel: true), Now));
        Assert.Equal(BillingLifecycleAction.None,
            BillingLifecycleDecider.Decide(Snapshot(SubscriptionStatus.Active, SubscriptionTier.Free, Now, account: false), Now));
    }

    [Fact]
    public void The_next_free_period_continues_from_the_old_end_or_starts_now_after_a_long_gap()
    {
        var (start, end) = BillingLifecycleDecider.NextFreePeriod(Now.AddDays(-1), Now);
        Assert.Equal(Now.AddDays(-1), start);
        Assert.Equal(Now.AddDays(-1).AddMonths(1), end);

        var (lateStart, lateEnd) = BillingLifecycleDecider.NextFreePeriod(Now.AddMonths(-5), Now);
        Assert.Equal(Now, lateStart);
        Assert.Equal(Now.AddMonths(1), lateEnd);
    }

    // ── The runner ───────────────────────────────────────────────────────────

    private sealed class FakeStore : IBillingLifecycleStore
    {
        public List<Guid> Due { get; } = [];
        public Dictionary<Guid, BillingLifecycleOutcome?> Outcomes { get; } = [];
        public HashSet<Guid> Throws { get; } = [];
        public int Created { get; set; }
        public DateTimeOffset? SeenNow { get; private set; }

        public Task<int> EnsureDefaultSubscriptionsAsync(DateTimeOffset now, int take, CancellationToken cancellationToken)
        {
            SeenNow = now;
            return Task.FromResult(Created);
        }

        public Task<IReadOnlyList<Guid>> ListDueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(Due);

        public Task<BillingLifecycleOutcome?> ApplyAsync(Guid subscriptionId, DateTimeOffset now, CancellationToken cancellationToken)
        {
            if (Throws.Contains(subscriptionId)) throw new InvalidOperationException("boom");
            return Task.FromResult(Outcomes[subscriptionId]);
        }
    }

    [Fact]
    public async Task A_pass_counts_each_outcome_uses_the_clock_and_survives_one_failing_subscription()
    {
        var ended = Guid.NewGuid(); var renewed = Guid.NewGuid(); var expired = Guid.NewGuid(); var broken = Guid.NewGuid(); var skipped = Guid.NewGuid();
        var store = new FakeStore { Created = 2 };
        store.Due.AddRange([ended, renewed, broken, expired, skipped]);
        store.Outcomes[ended] = BillingLifecycleOutcome.TrialEnded;
        store.Outcomes[renewed] = BillingLifecycleOutcome.Renewed;
        store.Outcomes[expired] = BillingLifecycleOutcome.Expired;
        store.Outcomes[skipped] = null;
        store.Throws.Add(broken);

        var summary = await new BillingLifecycleRunner(store, _clock.Object, NullLogger<BillingLifecycleRunner>.Instance)
            .RunOnceAsync(100, CancellationToken.None);

        Assert.Equal(new BillingLifecycleRunSummary(2, 1, 1, 1, 1), summary);
        Assert.Equal(Now, store.SeenNow);
    }

    // ── The plan a trial gives ───────────────────────────────────────────────

    [Fact]
    public async Task A_trialing_subscription_inside_its_period_gives_the_trialed_plan()
    {
        _subscriptions.Add(Make(SubscriptionStatus.Trialing, SubscriptionTier.Pro, TestBaselinePlans.ProId, Now.AddDays(-1), Now.AddDays(13), ["pro"]));

        Assert.Equal("pro", (await Resolver().ResolveAsync(AccountId, CancellationToken.None)).Code);
    }

    [Fact]
    public async Task A_trial_past_its_end_gives_the_free_plan()
    {
        _subscriptions.Add(Make(SubscriptionStatus.Trialing, SubscriptionTier.Pro, TestBaselinePlans.ProId, Now.AddDays(-15), Now.AddSeconds(-1), ["pro"]));

        Assert.Equal("free", (await Resolver().ResolveAsync(AccountId, CancellationToken.None)).Code);
    }

    // ── The subscription read ────────────────────────────────────────────────

    [Fact]
    public async Task An_account_without_a_stored_subscription_is_on_free_and_may_try_pro()
    {
        var overview = (await Query().Handle(new GetWorkspaceBillingSubscriptionQuery(WorkspaceId), CancellationToken.None)).Data!;

        Assert.Equal("free", overview.PlanCode);
        Assert.Equal("Active", overview.Status);
        Assert.Null(overview.PeriodEnd);
        Assert.Null(overview.NextChange);
        var offer = Assert.Single(overview.TrialOffers);
        Assert.Equal(("pro", BillingTrialPolicy.TrialDays), (offer.PlanCode, offer.Days));
    }

    [Fact]
    public async Task A_trial_shows_its_end_the_next_change_and_no_second_offer()
    {
        _subscriptions.Add(Make(SubscriptionStatus.Trialing, SubscriptionTier.Pro, TestBaselinePlans.ProId, Now.AddDays(-1), Now.AddDays(13), ["pro"]));

        var overview = (await Query().Handle(new GetWorkspaceBillingSubscriptionQuery(WorkspaceId), CancellationToken.None)).Data!;

        Assert.Equal(("pro", "Trialing"), (overview.PlanCode, overview.Status));
        Assert.Equal(Now.AddDays(13), overview.TrialEndsAt);
        Assert.Equal(new BillingSubscriptionNextChangeDto("TrialEnds", Now.AddDays(13)), overview.NextChange);
        Assert.Empty(overview.TrialOffers);
    }

    [Fact]
    public async Task After_a_trial_ended_on_free_the_family_is_not_offered_again()
    {
        _subscriptions.Add(Make(SubscriptionStatus.Active, SubscriptionTier.Free, TestBaselinePlans.FreeId, Now.AddDays(-1), Now.AddDays(29), ["pro"]));

        var overview = (await Query().Handle(new GetWorkspaceBillingSubscriptionQuery(WorkspaceId), CancellationToken.None)).Data!;

        Assert.Equal(("free", "Renews"), (overview.PlanCode, overview.NextChange!.Kind));
        Assert.Empty(overview.TrialOffers);
    }

    [Theory]
    [InlineData(false, false, "Ends")]
    [InlineData(true, false, "Cancels")]
    public async Task A_paid_subscription_shows_what_happens_at_its_period_end(bool cancel, bool _, string kind)
    {
        var sub = Make(SubscriptionStatus.Active, SubscriptionTier.Pro, TestBaselinePlans.ProId, Now.AddDays(-1), Now.AddDays(29));
        if (cancel) sub.ScheduleCancellation(UserId, Now);
        _subscriptions.Add(sub);

        var overview = (await Query().Handle(new GetWorkspaceBillingSubscriptionQuery(WorkspaceId), CancellationToken.None)).Data!;

        Assert.Equal(kind, overview.NextChange!.Kind);
        Assert.Empty(overview.TrialOffers);
    }

    [Fact]
    public async Task An_expired_subscription_shows_its_status_and_the_free_plan()
    {
        _subscriptions.Add(Make(SubscriptionStatus.Expired, SubscriptionTier.Pro, TestBaselinePlans.ProId, Now.AddDays(-40), Now.AddDays(-10), ["pro"]));

        var overview = (await Query().Handle(new GetWorkspaceBillingSubscriptionQuery(WorkspaceId), CancellationToken.None)).Data!;

        Assert.Equal(("free", "Expired"), (overview.PlanCode, overview.Status));
        Assert.Null(overview.NextChange);
        Assert.Empty(overview.TrialOffers);
    }

    // ── Starting a trial ─────────────────────────────────────────────────────

    private sealed class FakeTrialStore(BillingTrialStartResult result) : IBillingTrialStore
    {
        public (Guid Plan, string Family, int Days, DateTimeOffset At)? Seen { get; private set; }

        public Task<BillingTrialStartResult> StartAsync(
            Guid accountId, Guid workspaceId, Guid userId, Guid planId, string planFamily, int trialDays, DateTimeOffset at, CancellationToken ct)
        {
            Seen = (planId, planFamily, trialDays, at);
            return Task.FromResult(result);
        }
    }

    private StartBillingTrialCommandHandler Starter(FakeTrialStore store) => new(Catalog(), store, _requestContext.Object, _clock.Object);

    [Fact]
    public async Task A_started_trial_is_asked_of_the_store_with_the_catalog_plan_the_policy_length_and_the_clock()
    {
        var store = new FakeTrialStore(new(BillingTrialStartOutcome.Started, Now.AddDays(14)));

        var result = await Starter(store).Handle(new StartBillingTrialCommand(WorkspaceId, " PRO "), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(new BillingTrialDto("pro", "Pro", Now.AddDays(14), false), result.Data);
        Assert.Equal((TestBaselinePlans.ProId, "pro", 14, Now), store.Seen);
    }

    [Fact]
    public async Task A_repeat_of_the_running_trial_answers_with_it()
    {
        var store = new FakeTrialStore(new(BillingTrialStartOutcome.AlreadyTrialing, Now.AddDays(9)));

        var result = await Starter(store).Handle(new StartBillingTrialCommand(WorkspaceId, "pro"), CancellationToken.None);

        Assert.True(result.Data!.AlreadyStarted);
    }

    [Theory]
    [InlineData("enterprise")]
    [InlineData("free")]
    [InlineData("nope")]
    [InlineData(null)]
    public async Task A_plan_without_a_self_serve_trial_is_refused_before_the_store(string? code)
    {
        var store = new FakeTrialStore(new(BillingTrialStartOutcome.Started, Now.AddDays(14)));

        var result = await Starter(store).Handle(new StartBillingTrialCommand(WorkspaceId, code), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("billing.trial.not-available", result.TypedErrors.Single().Code);
        Assert.Null(store.Seen);
    }

    [Theory]
    [InlineData(BillingTrialStartOutcome.TrialUsed, "billing.trial.already-used")]
    [InlineData(BillingTrialStartOutcome.NotEligible, "billing.trial.not-eligible")]
    public async Task A_refused_start_is_a_conflict_with_a_stable_code(BillingTrialStartOutcome outcome, string code)
    {
        var store = new FakeTrialStore(new(outcome, null));

        var result = await Starter(store).Handle(new StartBillingTrialCommand(WorkspaceId, "pro"), CancellationToken.None);

        var error = result.TypedErrors.Single();
        Assert.Equal((code, Notrelix.Application.Common.Models.ApplicationErrorType.Conflict), (error.Code, error.Type));
    }
}
