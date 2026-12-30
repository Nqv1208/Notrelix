using Notrelix.Application.Common.Auditing;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Notrelix.Application.Common.Behaviors;
using Notrelix.Application.Common.Data;
using Notrelix.Application.Common.Diagnostics;
using Notrelix.Application.Common.Idempotency;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.Rules.Commands.CreateAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.SetAutomationRuleEnabled;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Capacity;
using Notrelix.Application.Features.Billing.Entitlements.Services;
using Notrelix.Application.Features.Billing.Public.Capacity;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Public.PageAuthorization;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Billing;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Billing.Usage;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Operations.Idempotency;
using Notrelix.Infrastructure.Services;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using BusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.Integration.Tests.Billing;

/// <summary>
/// Cross-boundary evidence for the M9 Billing capacity pack using the real
/// production graph (Application + Infrastructure + PostgreSQL):
/// <list type="bullet">
/// <item>TAC-XPK-BILLING-LAST-SLOT / TAC-BI-FLOW-03 — hard-quota production race</item>
/// <item>TAC-BI-008B / TAC-BI-FLOW-03 retry — usage write idempotency</item>
/// <item>BOUND-TX-003 / TAC-BI-FLOW-03 compensation — failure atomicity</item>
/// <item>TAC-BI-FLOW-04 / TAC-BI-008C — production lifecycle feeds the ledger</item>
/// <item>TAC-BI-FLOW-02 — release at full capacity preserves the finite ceiling</item>
/// <item>TAC-BI-FLOW-03 — a disabled rule still occupies its capacity slot</item>
/// <item>TAC-BI-006 retry — same idempotency key never double-uses capacity; usage is workspace-isolated</item>
/// </list>
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class BillingCapacityFlowIntegrationTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public BillingCapacityFlowIntegrationTests(PostgresTestContainer db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();

        // The reset empties the plan catalog too; an account without a subscription is on the Free plan.
        await using var seed = _db.CreateOwnerContext(new FakeCurrentTenantContext());
        await Notrelix.Infrastructure.Billing.PlanCatalogSeed.EnsureAsync(seed);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static BillingLimitResolver NewLimits(IBillingDbContext ctx, IDateTimeProvider clock) =>
        new(ctx, clock,
            new Notrelix.Application.Features.Billing.Plans.BillingPlanResolver(ctx, clock, new Notrelix.Application.Features.Billing.Plans.BillingPlanCatalogReader(ctx)));

    // These tests use the owner login, which has no session for the account count to check access against: the count is
    // read from the ledger directly (its access rule is proven on the application login), the lock stays the real one.
    private static IBillingUsageReader NewUsage(IBillingDbContext ctx)
    {
        var real = new Notrelix.Infrastructure.Billing.BillingUsageReader((ApplicationDbContext)ctx);
        var usage = new Mock<IBillingUsageReader>();
        usage.Setup(u => u.LockCapacityAdmissionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid account, CancellationToken ct) => real.LockCapacityAdmissionAsync(account, ct));
        usage.Setup(u => u.GetCapacityUsedAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (Guid account, Guid? _, string code, CancellationToken ct) =>
                await ctx.FeatureUsageLedger.Where(l => l.AccountId == account && l.FeatureCode == code)
                    .SumAsync(l => (decimal?)l.Delta, ct) ?? 0);
        return usage.Object;
    }

    private static BillingCapabilityFactsProvider NewFacts(IBillingDbContext ctx, IDateTimeProvider clock) =>
        new(ctx, NewUsage(ctx), NewLimits(ctx, clock));

    private static BillingCapacityActions NewCapacity(IBillingDbContext ctx, IDateTimeProvider clock) =>
        new(ctx, NewFacts(ctx, clock), NewUsage(ctx), NewLimits(ctx, clock));

    [Fact(DisplayName = "TAC-XPK-BILLING-LAST-SLOT - two concurrent enables, one remaining slot")]
    public async Task TwoConcurrentEnableCommands_OneRemainingSlot_ExactlyOneWins_AndOneSlotConsumed()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedWorkspaceFeatureUsageAsync(accountId, workspaceId, currentUsage: 0, hardLimit: 1);

        using var provider = CreateProvider(accountId, ownerId, new BillingCapabilityFact(
            IsAvailable: true, Limit: 1, Used: 0, Remaining: 1));

        // Drafts take no slot, so both creates succeed; only the enables compete for the single slot.
        var firstId = (await SendCreateAsync(provider, "automation-race-create-a", CreateRuleCommand(workspaceId, "Race Rule A", "race-a"))).Data;
        var secondId = (await SendCreateAsync(provider, "automation-race-create-b", CreateRuleCommand(workspaceId, "Race Rule B", "race-b"))).Data;

        using var firstScope = provider.CreateScope();
        BindKey(firstScope, "automation-race-key-a");
        using var secondScope = provider.CreateScope();
        BindKey(secondScope, "automation-race-key-b");

        var outcomes = await Task.WhenAll(
            SendEnableOnceAsync(firstScope, firstId, "Race Rule A"),
            SendEnableOnceAsync(secondScope, secondId, "Race Rule B"));

        outcomes.Count(o => o.Outcome == CreateRuleOutcome.Succeeded)
            .Should().Be(1, "exactly one of the concurrent enables may win the single remaining slot");
        outcomes.Where(o => o.Outcome != CreateRuleOutcome.Succeeded)
            .Should().OnlyContain(o => o.Outcome == CreateRuleOutcome.VersionConflict
                || o.Outcome == CreateRuleOutcome.UniqueConflict
                || o.Outcome == CreateRuleOutcome.CapacityExceeded
                || o.Outcome == CreateRuleOutcome.GateRejected,
                "the losing request must receive a canonical capacity/concurrency failure");
        var winner = outcomes.Single(o => o.Outcome == CreateRuleOutcome.Succeeded);

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        (await verify.AutomationRules.IgnoreQueryFilters()
                .CountAsync(r => r.WorkspaceId == workspaceId && r.Status == AutomationRuleStatus.Active))
            .Should().Be(1, "a loser that reached SaveChanges must roll back its enable atomically");

        var usage = await verify.WorkspaceFeatureUsages
            .SingleAsync(w => w.AccountId == accountId && w.WorkspaceId == workspaceId);
        usage.CurrentUsage.Should().Be(1m, "exactly one capacity slot is consumed");
        usage.HardLimit.Should().Be(1m);
        usage.Version.Should().Be(2, "the authoritative usage row advanced exactly once via the version token");

        var ledger = await verify.FeatureUsageLedger
            .Where(l => l.AccountId == accountId
                && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule)
            .ToListAsync();
        ledger.Should().HaveCount(1, "the one consumed slot records exactly one ledger effect");
        ledger.Single().Delta.Should().Be(1m);
        ledger.Single().ReferenceResource.Should().Be(winner.RuleId.ToString());
    }

    [Fact(DisplayName = "TAC-BI-008B - usage write idempotency on the real DB")]
    public async Task SameLogicalOperation_CapacityReplaysWithoutDoubleEffect_AndConflictingPayloadFails()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedEntitlementAsync(accountId, limit: 5);

        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, ownerId);
        await using var context = _db.CreateOwnerContext(tenant);
        await using var tx = await context.Database.BeginTransactionAsync();
        var capacity = NewCapacity(context, clock.Object);

        var op = new BillingCapacityOperationIdentity(
            accountId, workspaceId, BillingCapabilityCode.AutomationRule,
            Amount: 1, LogicalOperationId: Guid.NewGuid(), SourceResource: "rule-a",
            ActorUserId: ownerId, OccurredAt: clock.Object.UtcNow);

        var first = await capacity.ConsumeAsync(new ConsumeCapacityRequest(op), CancellationToken.None);
        first.AlreadyConsumed.Should().BeFalse("first execution reserves the slot");
        first.Remaining.Should().Be(4m);
        await context.SaveChangesAsync();

        var replay = await capacity.ConsumeAsync(new ConsumeCapacityRequest(op), CancellationToken.None);
        replay.AlreadyConsumed.Should().BeTrue("the same logical operation replays its first result");
        replay.Remaining.Should().Be(4m);
        await context.SaveChangesAsync();

        var conflicting = op with { SourceResource = "rule-b" };
        var conflict = () => capacity.ConsumeAsync(new ConsumeCapacityRequest(conflicting), CancellationToken.None);
        await conflict.Should().ThrowAsync<CapacityOperationConflictException>(
            "reusing an executed logical operation id with a different payload is a deterministic conflict");
        await context.SaveChangesAsync();

        var releaseOp = new BillingCapacityOperationIdentity(
            accountId, workspaceId, BillingCapabilityCode.AutomationRule,
            Amount: 1, LogicalOperationId: Guid.NewGuid(), SourceResource: "rule-a",
            ActorUserId: ownerId, OccurredAt: clock.Object.UtcNow);
        var release = await capacity.ReleaseAsync(new ReleaseCapacityRequest(releaseOp), CancellationToken.None);
        release.AlreadyReleased.Should().BeFalse("release returns the slot to the pool");
        release.Remaining.Should().Be(5m);
        await context.SaveChangesAsync();
        var releaseReplay = await capacity.ReleaseAsync(new ReleaseCapacityRequest(releaseOp), CancellationToken.None);
        releaseReplay.AlreadyReleased.Should().BeTrue("a repeated release is deduplicated");
        releaseReplay.Remaining.Should().Be(5m);
        await tx.CommitAsync();

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var ledger = await verify.FeatureUsageLedger
            .Where(l => l.AccountId == accountId
                && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule)
            .ToListAsync();
        ledger.Should().HaveCount(2, "one +1 consume and one -1 release, never a retry duplicate");
        ledger.Count(l => l.Delta == 1).Should().Be(1);
        ledger.Count(l => l.Delta == -1).Should().Be(1);
        var usage = await verify.WorkspaceFeatureUsages
            .SingleAsync(w => w.AccountId == accountId && w.WorkspaceId == workspaceId);
        usage.CurrentUsage.Should().Be(0m, "the released capacity is restored");
        usage.HardLimit.Should().Be(5m);
    }

    [Fact(DisplayName = "TAC-BI-FLOW-02 - direct last-slot race, two transactions, exactly one wins")]
    public async Task DirectAction_LastSlotRace_TwoTransactions_ExactlyOneWins()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedWorkspaceFeatureUsageAsync(accountId, workspaceId, currentUsage: 1, hardLimit: 2);
        await SeedEntitlementAsync(accountId, limit: 2);
        await SeedLedgerDeltaAsync(accountId, workspaceId, 1, ownerId); // coherent ledger backing the reserved usage row

        await using (var beforeVerify = _db.CreateOwnerContext(SystemTenant()))
        {
            (await beforeVerify.FeatureUsageLedger.CountAsync(l =>
                    l.AccountId == accountId && l.WorkspaceId == workspaceId
                    && l.FeatureCode == BillingCapabilityCode.AutomationRule))
                .Should().Be(1, "the race starts with exactly one committed baseline usage effect");
        }

        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        async Task<(bool Won, Guid LogicalOperationId)> TryConsumeAsync(string sourceResource, Guid logicalOperationId)
        {
            var tenant = new FakeCurrentTenantContext();
            tenant.SetWorkspace(accountId, workspaceId, ownerId);
            await using var ctx = _db.CreateOwnerContext(tenant);
            var capacity = NewCapacity(ctx, clock.Object);
            var op = new BillingCapacityOperationIdentity(
                accountId, workspaceId, BillingCapabilityCode.AutomationRule,
                Amount: 1, LogicalOperationId: logicalOperationId, SourceResource: sourceResource,
                ActorUserId: ownerId, OccurredAt: clock.Object.UtcNow);
            await using var tx = await ctx.Database.BeginTransactionAsync();
            try
            {
                var result = await capacity.ConsumeAsync(new ConsumeCapacityRequest(op), CancellationToken.None);
                await ctx.SaveChangesAsync();
                await tx.CommitAsync();
                return (!result.AlreadyConsumed, logicalOperationId);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Lost the optimistic-concurrency race at SaveChanges.
                return (false, logicalOperationId);
            }
            catch (BusinessRuleException)
            {
                // Lost the last slot before SaveChanges: the usage load observed
                // the winner's committed current usage and the Domain limit guard
                // denied the new consumption. Both mechanisms are legitimate
                // single-winner outcomes of the same race.
                return (false, logicalOperationId);
            }
        }

        var contenderIds = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() };
        var outcomes = await Task.WhenAll(
            TryConsumeAsync("slot-a", contenderIds[0]),
            TryConsumeAsync("slot-b", contenderIds[1]));

        outcomes.Count(o => o.Won).Should().Be(1, "exactly one transaction wins the single remaining slot");
        var winner = outcomes.Single(o => o.Won);
        var loser = outcomes.Single(o => !o.Won);
        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var usage = await verify.WorkspaceFeatureUsages
            .SingleAsync(w => w.AccountId == accountId && w.WorkspaceId == workspaceId);
        usage.CurrentUsage.Should().Be(2m, "exactly one capacity slot is consumed into the reserved row");
        usage.Version.Should().Be(2, "the version token advanced exactly once for the single winning consume");
        var ledger = await verify.FeatureUsageLedger
            .Where(l => l.AccountId == accountId
                && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule)
            .ToListAsync();
        ledger.Should().HaveCount(2, "the coherent baseline ledger plus exactly one new winning effect");
        ledger.Should().ContainSingle(l =>
                l.Delta == 1m && l.ReferenceResource == "historical-usage",
            "the seeded baseline effect is untouched by the race");
        ledger.Should().ContainSingle(l => l.LogicalOperationId == winner.LogicalOperationId,
            "exactly one new ledger effect belongs to the winning contender");
        ledger.Should().NotContain(l => l.LogicalOperationId == loser.LogicalOperationId,
            "the losing contender never records a ledger effect");
    }

    [Fact(DisplayName = "TAC-BI-FLOW-02 - first-use bootstrap race, two transactions, both served")]
    public async Task FirstUse_ConcurrentConsumes_OnFreshScope_BothSucceed_NoFalseUniqueConflict()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedEntitlementAsync(accountId, limit: 2);
        // Intentionally NO WorkspaceFeatureUsage row — both consumers race the atomic first-use seed.

        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        async Task<bool> TryConsumeAsync(string sourceResource)
        {
            var tenant = new FakeCurrentTenantContext();
            tenant.SetWorkspace(accountId, workspaceId, ownerId);
            await using var ctx = _db.CreateOwnerContext(tenant);
            var capacity = NewCapacity(ctx, clock.Object);
            var op = new BillingCapacityOperationIdentity(
                accountId, workspaceId, BillingCapabilityCode.AutomationRule,
                Amount: 1, LogicalOperationId: Guid.CreateVersion7(), SourceResource: sourceResource,
                ActorUserId: ownerId, OccurredAt: clock.Object.UtcNow);
            await using var tx = await ctx.Database.BeginTransactionAsync();
            try
            {
                var result = await capacity.ConsumeAsync(new ConsumeCapacityRequest(op), CancellationToken.None);
                await ctx.SaveChangesAsync();
                await tx.CommitAsync();
                return !result.AlreadyConsumed;
            }
            catch (DbUpdateConcurrencyException)
            {
                return false;
            }
        }

        var outcomes = await Task.WhenAll(TryConsumeAsync("boot-a"), TryConsumeAsync("boot-b"));
        outcomes.Should().OnlyContain(o => o,
            "the atomic first-use seed must serve both consumers up to the limit, never a false unique-scope conflict");

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var usage = await verify.WorkspaceFeatureUsages
            .SingleAsync(w => w.AccountId == accountId && w.WorkspaceId == workspaceId);
        usage.CurrentUsage.Should().Be(2m, "both consumers succeeded against the finite limit of 2");
        usage.HardLimit.Should().Be(2m);
        var ledger = await verify.FeatureUsageLedger
            .Where(l => l.AccountId == accountId
                && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule)
            .ToListAsync();
        ledger.Should().HaveCount(2, "two distinct logical operations record two +1 effects");
        ledger.Should().OnlyContain(l => l.Delta == 1m);
    }

    [Fact(DisplayName = "TAC-BI-FLOW-02 - first-use seeds CurrentUsage from the ledger sum")]
    public async Task FirstUse_WithPriorLedgerHistory_SeedsCurrentUsageFromLedgerSum()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedEntitlementAsync(accountId, limit: 5);
        await SeedLedgerDeltaAsync(accountId, workspaceId, 2, ownerId); // committed history, no WFU row yet

        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, ownerId);
        await using var context = _db.CreateOwnerContext(tenant);
        await using var tx = await context.Database.BeginTransactionAsync();
        var capacity = NewCapacity(context, clock.Object);
        var op = new BillingCapacityOperationIdentity(
            accountId, workspaceId, BillingCapabilityCode.AutomationRule,
            Amount: 1, LogicalOperationId: Guid.CreateVersion7(), SourceResource: "materialized-history",
            ActorUserId: ownerId, OccurredAt: clock.Object.UtcNow);

        var result = await capacity.ConsumeAsync(new ConsumeCapacityRequest(op), CancellationToken.None);

        result.Remaining.Should().Be(2m, "two historical units are already consumed from the five-unit grant");
        await context.SaveChangesAsync();
        await tx.CommitAsync();

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var usage = await verify.WorkspaceFeatureUsages
            .SingleAsync(w => w.AccountId == accountId && w.WorkspaceId == workspaceId);
        usage.CurrentUsage.Should().Be(3m, "the seed materialized the ledger sum (2) and the new consume added 1");
        usage.HardLimit.Should().Be(5m);
        var ledger = await verify.FeatureUsageLedger
            .Where(l => l.AccountId == accountId
                && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule)
            .ToListAsync();
        ledger.Should().HaveCount(2);
        ledger.Should().ContainSingle(l => l.Delta == 2m);
        ledger.Should().ContainSingle(l => l.Delta == 1m);
    }

    [Fact(DisplayName = "BOUND-TX-003 - capacity consume rolls back with downstream failure")]
    public async Task ConsumeThenDownstreamFailure_EverythingRollsBack_NoCapacityOrLedgerEffect()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedEntitlementAsync(accountId, limit: 5);

        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, ownerId);
        await using var context = _db.CreateOwnerContext(tenant);
        var rls = new RlsSessionContext(
            context,
            Options.Create(new RlsOptions { Enabled = true, SetSessionContext = true }),
            tenant);
        using var loggerFactory = LoggerFactory.Create(_ => { });
        var session = new EfRequestDataSession(
            context,
            rls,
            loggerFactory.CreateLogger<EfRequestDataSession>());

        var op = new BillingCapacityOperationIdentity(
            accountId, workspaceId, BillingCapabilityCode.AutomationRule,
            Amount: 1, LogicalOperationId: Guid.NewGuid(), SourceResource: "rule-compensated",
            ActorUserId: ownerId, OccurredAt: clock.Object.UtcNow);

        Func<Task<bool>> attempt = () => session.ExecuteAsync<bool>(
            new RequestDataSessionOptions(
                RequestDataAccess.Transactional,
                ApplyTenantScope: true,
                ApplyResourceScope: false),
            async ct =>
            {
                var capacity = NewCapacity(context, clock.Object);
                await capacity.ConsumeAsync(new ConsumeCapacityRequest(op), ct);
                throw new ConflictException("simulated AutomationRule persistence failure");
            },
            CancellationToken.None);

        await attempt.Should().ThrowAsync<ConflictException>(
            "the downstream failure surfaces to the caller");
        await using (var verify = _db.CreateOwnerContext(SystemTenant()))
        {
            (await verify.WorkspaceFeatureUsages
                    .CountAsync(w => w.AccountId == accountId && w.WorkspaceId == workspaceId))
                .Should().Be(0, "a rolled-back session leaves no usage row");
            (await verify.FeatureUsageLedger
                    .CountAsync(l => l.AccountId == accountId && l.WorkspaceId == workspaceId))
                .Should().Be(0, "a rolled-back session leaves no ledger effect");
        }
    }

    [Fact(DisplayName = "TAC-BI-008C - real capability reflects production AutomationRule lifecycle")]
    public async Task RealCapabilityLifecycle_EnableRules_ConsumesSlots_ThenEnableRejectsAtLimit()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedEntitlementAsync(accountId, limit: 3);

        using var provider = CreateProvider(accountId, ownerId, gateFact: null);
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        (await ReadRemainingAsync(accountId, workspaceId, clock.Object))
            .Should().Be(3, "capability before any enable reflects the granted limit");

        var ruleIds = new List<Guid>();
        for (var i = 1; i <= 4; i++)
        {
            var created = await SendCreateAsync(provider, $"automation-lifecycle-create-{i}", CreateRuleCommand(workspaceId, $"Lifecycle Rule {i}", $"lifecycle-{i}"));
            created.Succeeded.Should().BeTrue("a Draft takes no plan slot, so creating it is never refused by the limit");
            ruleIds.Add(created.Data);
        }

        (await ReadRemainingAsync(accountId, workspaceId, clock.Object))
            .Should().Be(3, "Drafts do not consume capacity");

        for (var i = 0; i < 3; i++)
        {
            var enabled = await SendEnableAsync(provider, $"automation-lifecycle-enable-{i}", ruleIds[i]);
            enabled.Succeeded.Should().BeTrue($"rule {i + 1} fits under the plan limit");
            (await ReadRemainingAsync(accountId, workspaceId, clock.Object))
                .Should().Be(2 - i, "each enabled rule consumes exactly one ledgered slot");
        }

        var fourth = await SendEnableOnceAsync(provider, ruleIds[3], "Lifecycle Rule 4");
        fourth.Outcome.Should().Be(CreateRuleOutcome.CapacityExceeded, "the fourth enable exceeds the plan limit");

        (await ReadRemainingAsync(accountId, workspaceId, clock.Object)).Should().Be(0);

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        (await verify.AutomationRules.IgnoreQueryFilters()
                .CountAsync(r => r.WorkspaceId == workspaceId && r.Status == AutomationRuleStatus.Active))
            .Should().Be(3, "no rule is enabled past the limit");
        (await verify.FeatureUsageLedger.CountAsync(l =>
                l.AccountId == accountId && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule && l.Delta == 1))
            .Should().Be(3, "the production lifecycle writes the ledger; capability follows it");
        var usage = await verify.WorkspaceFeatureUsages
            .SingleAsync(w => w.AccountId == accountId && w.WorkspaceId == workspaceId);
        usage.CurrentUsage.Should().Be(3m);
    }

    [Fact(DisplayName = "TAC-BI-FLOW-02 - release at full capacity keeps the finite ceiling")]
    public async Task ReleaseAtFullCapacity_PreservesFiniteCeiling_AndRestoresHeadroom()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedEntitlementAsync(accountId, limit: 2);

        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, ownerId);
        await using var context = _db.CreateOwnerContext(tenant);
        await using var tx = await context.Database.BeginTransactionAsync();
        var capacity = NewCapacity(context, clock.Object);

        // Drive the two-unit grant to full capacity through the real production
        // capacity action: two distinct consumes journal +1 each in the ledger.
        var first = await capacity.ConsumeAsync(
            new ConsumeCapacityRequest(CapacityOperation(accountId, workspaceId, ownerId, clock.Object, "release-slot-a")),
            CancellationToken.None);
        first.AlreadyConsumed.Should().BeFalse();
        first.Remaining.Should().Be(1m, "the first consume leaves one headroom under the two-unit grant");
        await context.SaveChangesAsync();

        var second = await capacity.ConsumeAsync(
            new ConsumeCapacityRequest(CapacityOperation(accountId, workspaceId, ownerId, clock.Object, "release-slot-b")),
            CancellationToken.None);
        second.AlreadyConsumed.Should().BeFalse();
        second.Remaining.Should().Be(0m, "the second consume fills the two-unit grant exactly");
        await context.SaveChangesAsync();

        // The real capability fact is exhausted: the provider's ledger authority
        // reports Used == Limit, so requesting another unit is unavailable. This is
        // exactly the state the regressed branch must preserve — release must keep
        // the finite ceiling instead of collapsing it to zero.
        var exhausted = await NewFacts(context, clock.Object)
            .GetCapabilityAsync(accountId, workspaceId, BillingCapabilityCode.AutomationRule, requestedAmount: 1, CancellationToken.None);
        exhausted.Should().NotBeNull();
        exhausted!.IsAvailable.Should().BeFalse("at full capacity the requested unit no longer fits the grant");
        exhausted.Limit.Should().Be(2, "the finite grant stays the reported ceiling");
        exhausted.Used.Should().Be(2, "the ledger authority reports both consumed units");
        exhausted.Remaining.Should().Be(0);

        var release = await capacity.ReleaseAsync(
            new ReleaseCapacityRequest(CapacityOperation(accountId, workspaceId, ownerId, clock.Object, "release-at-full")),
            CancellationToken.None);

        release.AlreadyReleased.Should().BeFalse("release at full capacity restores headroom, never zeroes the grant");
        release.Remaining.Should().Be(1m, "releasing one of the two granted units leaves one headroom");
        await context.SaveChangesAsync();
        await tx.CommitAsync();

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var usage = await verify.WorkspaceFeatureUsages
            .SingleAsync(w => w.AccountId == accountId && w.WorkspaceId == workspaceId);
        usage.CurrentUsage.Should().Be(1m);
        usage.HardLimit.Should().Be(2m, "the finite grant remains the ceiling after the release");
        usage.Version.Should().Be(4, "the reserved row advanced through the two consumes and the release");
        var ledger = await verify.FeatureUsageLedger
            .Where(l => l.AccountId == accountId
                && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule)
            .ToListAsync();
        ledger.Should().HaveCount(3, "two consumes (+1) and one release (-1) journal exactly three effects");
        ledger.Count(l => l.Delta == 1m).Should().Be(2);
        ledger.Count(l => l.Delta == -1m).Should().Be(1);
    }

    [Fact(DisplayName = "TAC-BI-FLOW-03 - disabling an enabled rule releases its capacity slot")]
    public async Task DisablingAnEnabledRule_ReleasesCapacity()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedEntitlementAsync(accountId, limit: 3);

        using var provider = CreateProvider(accountId, ownerId, gateFact: null);
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        var created = await SendCreateAsync(provider, "disable-key-1", CreateRuleCommand(workspaceId, "Disabled Rule", "disable-me"));
        created.Succeeded.Should().BeTrue();
        (await ReadRemainingAsync(accountId, workspaceId, clock.Object))
            .Should().Be(3, "a Draft takes no slot");

        (await SendEnableAsync(provider, "disable-enable-key", created.Data)).Succeeded.Should().BeTrue();
        (await ReadRemainingAsync(accountId, workspaceId, clock.Object))
            .Should().Be(2, "enabling consumes one slot");

        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "disable-rule-attempt");
            var disabled = await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new SetAutomationRuleEnabledCommand(created.Data, false, ExpectedVersion: 1));
            disabled.Succeeded.Should().BeTrue();
        }

        (await ReadRemainingAsync(accountId, workspaceId, clock.Object))
            .Should().Be(3, "disabling a rule returns its slot to the pool");

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var rule = await verify.AutomationRules.IgnoreQueryFilters()
            .SingleAsync(r => r.Id == created.Data);
        rule.Status.Should().Be(AutomationRuleStatus.Disabled);
        var usage = await verify.WorkspaceFeatureUsages
            .SingleAsync(w => w.AccountId == accountId && w.WorkspaceId == workspaceId);
        usage.CurrentUsage.Should().Be(0m, "no enabled rule is left");
        (await verify.FeatureUsageLedger.CountAsync(l =>
                l.AccountId == accountId && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule && l.Delta == 1))
            .Should().Be(1, "exactly the one enable consume is ledgered");
        (await verify.FeatureUsageLedger.CountAsync(l =>
                l.AccountId == accountId && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule && l.Delta == -1))
            .Should().Be(1, "the disable writes exactly one release effect");
    }

    [Fact(DisplayName = "TAC-BI-006 - enable retried with the same key never double-uses capacity")]
    public async Task EnableRule_Retried_ConsumesOneSlotOnly()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        await SeedEntitlementAsync(accountId, limit: 3);

        using var provider = CreateProvider(accountId, ownerId, gateFact: null);
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        var created = await SendCreateAsync(provider, "retry-same-key", CreateRuleCommand(workspaceId, "Retried Rule", "retry-me"));
        created.Succeeded.Should().BeTrue();

        (await SendEnableAsync(provider, "retry-enable-key", created.Data)).Succeeded.Should().BeTrue();
        (await SendEnableAsync(provider, "retry-enable-key", created.Data)).Succeeded.Should().BeTrue("an enable of an enabled rule is a no-op");

        (await ReadRemainingAsync(accountId, workspaceId, clock.Object))
            .Should().Be(2, "the replayed enable must not consume a second slot");

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        (await verify.AutomationRules.IgnoreQueryFilters().CountAsync(r => r.WorkspaceId == workspaceId))
            .Should().Be(1, "the retry must not create a second rule");
        (await verify.FeatureUsageLedger.CountAsync(l =>
                l.AccountId == accountId && l.WorkspaceId == workspaceId
                && l.FeatureCode == BillingCapabilityCode.AutomationRule && l.Delta == 1))
            .Should().Be(1, "the retry must not record a second +1 ledger effect");
    }

    [Fact(DisplayName = "TAC-BI-006 - enabling a rule in one workspace does not consume capacity of another")]
    public async Task EnableRuleInOneWorkspace_DoesNotConsumeCapacityOfAnother()
    {
        var (accountId, ownerId, workspaceIdA) = await SeedWorkspaceStackAsync();
        var workspaceIdB = await SeedAdditionalWorkspaceAsync(accountId, ownerId, "Billing WS B", $"billing-ws-b-{Guid.NewGuid():N}");
        await SeedEntitlementAsync(accountId, limit: 3);

        using var provider = CreateProvider(accountId, ownerId, gateFact: null);
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        var created = await SendCreateAsync(provider, "iso-key-a", CreateRuleCommand(workspaceIdA, "Isolation Rule", "iso-a"));
        created.Succeeded.Should().BeTrue();
        (await SendEnableAsync(provider, "iso-enable-a", created.Data)).Succeeded.Should().BeTrue();

        (await ReadRemainingAsync(accountId, workspaceIdA, clock.Object))
            .Should().Be(2, "workspace A consumed one slot on enable");
        (await ReadRemainingAsync(accountId, workspaceIdB, clock.Object))
            .Should().Be(3, "workspace B is untouched by workspace A's usage under the same account grant");
    }

    private static CreateAutomationRuleCommand CreateRuleCommand(Guid workspaceId, string name, string path) =>
        new(workspaceId, name, "ItemCreated", "Webhook", $$"""{"webhookPath":"{{path}}"}""");

    private static BillingCapacityOperationIdentity CapacityOperation(
        Guid accountId,
        Guid workspaceId,
        Guid actorUserId,
        IDateTimeProvider clock,
        string sourceResource)
        => new(
            accountId, workspaceId, BillingCapabilityCode.AutomationRule,
            Amount: 1, LogicalOperationId: Guid.CreateVersion7(), SourceResource: sourceResource,
            ActorUserId: actorUserId, OccurredAt: clock.UtcNow);

    private static async Task<Result<Guid>> SendCreateAsync(
        ServiceProvider provider,
        string key,
        CreateAutomationRuleCommand command)
    {
        using var scope = provider.CreateScope();
        BindKey(scope, key);
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(command);
    }

    private static void BindKey(IServiceScope scope, string key) =>
        scope.ServiceProvider.GetRequiredService<IIdempotencyExecutionContextWriter>()
            .Set(key, IdempotencyExecutionSource.Internal);

    private static async Task<Result> SendEnableAsync(ServiceProvider provider, string key, Guid ruleId)
    {
        using var scope = provider.CreateScope();
        BindKey(scope, key);
        return await scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new SetAutomationRuleEnabledCommand(ruleId, true, ExpectedVersion: 1));
    }

    private static async Task<CreateRuleAttempt> SendEnableOnceAsync(IServiceScope scope, Guid ruleId, string name)
    {
        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new SetAutomationRuleEnabledCommand(ruleId, true, ExpectedVersion: 1));
            return result.Succeeded
                ? new CreateRuleAttempt(CreateRuleOutcome.Succeeded, name, ruleId)
                : new CreateRuleAttempt(CreateRuleOutcome.GateRejected, name, null);
        }
        catch (PreconditionFailedException)
        {
            return new CreateRuleAttempt(CreateRuleOutcome.VersionConflict, name, null);
        }
        catch (ConflictException)
        {
            return new CreateRuleAttempt(CreateRuleOutcome.UniqueConflict, name, null);
        }
        catch (BusinessRuleException bre) when (bre.RuleCode == BillingRuleCodes.Billing_Usage_FeatureLimitExceeded)
        {
            return new CreateRuleAttempt(CreateRuleOutcome.CapacityExceeded, name, null);
        }
    }

    private static async Task<CreateRuleAttempt> SendEnableOnceAsync(ServiceProvider provider, Guid ruleId, string name)
    {
        using var scope = provider.CreateScope();
        BindKey(scope, $"enable-once-{ruleId:N}");
        return await SendEnableOnceAsync(scope, ruleId, name);
    }

    private ServiceProvider CreateProvider(Guid accountId, Guid userId, BillingCapabilityFact? gateFact)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetAccount(accountId, userId);

        var requestContextMock = new Mock<ICurrentRequestContext>();
        requestContextMock.Setup(r => r.UserId).Returns(userId);
        requestContextMock.Setup(r => r.RequireAccountId()).Returns(accountId);

        var credentialMock = new Mock<ICurrentCredentialContext>();
        credentialMock.Setup(c => c.Kind).Returns(CredentialKind.UserSession);

        var currentUserMock = new Mock<ICurrentUser>();
        currentUserMock.Setup(c => c.UserId).Returns(userId);
        currentUserMock.Setup(c => c.IsAuthenticated).Returns(true);

        var clockMock = new Mock<IDateTimeProvider>();
        clockMock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();

        services.AddSingleton(new MediatRServiceConfiguration());
        services.AddScoped<IMediator, Mediator>();
        services.AddScoped<ISender>(sp => sp.GetRequiredService<IMediator>());

        services.AddSingleton(requestContextMock.Object);
        services.AddSingleton<ICurrentTenantContext>(tenant);
        services.AddSingleton(credentialMock.Object);
        services.AddSingleton(currentUserMock.Object);
        services.AddSingleton(clockMock.Object);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new Mock<Notrelix.Application.Common.Context.IClientMetadata>().Object);
        // AUT-020: capacity flows create Webhook rules, which never reach the Work port.
        services.AddSingleton(new Moq.Mock<Notrelix.Application.Features.Automation.Ports.WorkManagement.IWorkActionPort>().Object);
        services.AddScoped<Notrelix.Application.Features.Automation.Rules.Services.AutomationExecutorAuthority>();

        services.AddSingleton<IRequestDescriptorRegistry>(
            RequestDescriptorRegistry.Create(typeof(CreateAutomationRuleCommand).Assembly));

        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExceptionMappingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(RequestContractBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExecutionContextBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(DataSessionBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AccessControlBehavior<,>));
        services.TryAddScoped<IDeniedAttemptRecorder>(_ => new Mock<IDeniedAttemptRecorder>().Object);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(IdempotencyBehavior<,>));

        services.AddScoped<ApplicationDbContext>(sp =>
            _db.CreateOwnerContext(sp.GetRequiredService<ICurrentTenantContext>()));
        services.AddScoped<IWorkspaceDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IAccountDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IGovernanceDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IWorkManagementDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IDocumentDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<ICollaborationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IAutomationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IIntegrationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());

        services.AddSingleton<IOptions<RlsOptions>>(Options.Create(new RlsOptions
        {
            Enabled = true,
            SetSessionContext = true,
        }));
        services.AddScoped<IRlsSessionContext, RlsSessionContext>();
        services.AddScoped<IRequestDataSession, EfRequestDataSession>();

        services.AddSingleton<PipelineMetrics>();
        services.AddSingleton<IAccessPolicyEvaluator, AccessPolicyEngine>();
        services.AddScoped<IPageAuthorizationFacts, PostgresPageAuthorizationFacts>();
        services.AddScoped<IAccessFactsProvider>(sp =>
            new PostgresAccessFactsProvider(
                sp.GetRequiredService<ApplicationDbContext>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IPageAuthorizationFacts>(),
                new FakeBillingSubscriptionFacts()));
        services.AddGovernanceInfrastructure(new ConfigurationBuilder().Build());

        services.AddScoped<IResourceLocator, ResourceLocator>();
        services.AddScoped<global::Notrelix.Application.Common.Tenancy.ITenantBootstrapStore, TenantBootstrapStore>();

        services.AddScoped<Notrelix.Application.Common.Context.ExecutionContext>();
        services.AddScoped<IExecutionContextAccessor>(sp =>
            sp.GetRequiredService<Notrelix.Application.Common.Context.ExecutionContext>());
        services.AddScoped<IExecutionContextReader>(sp =>
            sp.GetRequiredService<Notrelix.Application.Common.Context.ExecutionContext>());

        services.AddOptions<IdempotencyOptions>().Configure(_ => { });
        services.AddSingleton<IIdempotencyRequestFingerprint, JsonIdempotencyRequestFingerprint>();
        services.AddSingleton<IIdempotencyReplayPolicy, DefaultIdempotencyReplayPolicy>();
        services.AddScoped<IdempotencyPartitionFactory>();
        services.AddScoped<IIdempotencyStore>(sp =>
            new EfIdempotencyStore(
                sp.GetRequiredService<ApplicationDbContext>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IOptions<IdempotencyOptions>>()));
        services.AddScoped<IdempotencyExecutionContext>();
        services.AddScoped<IIdempotencyExecutionContext>(sp =>
            sp.GetRequiredService<IdempotencyExecutionContext>());
        services.AddScoped<IIdempotencyExecutionContextWriter>(sp =>
            sp.GetRequiredService<IdempotencyExecutionContext>());

        services.AddScoped<IBillingDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        if (gateFact is not null)
        {
            var billingMock = new Mock<IBillingCapabilityFacts>();
            billingMock
                .Setup(b => b.GetCapabilityAsync(
                    It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(gateFact);
            services.AddSingleton<IBillingCapabilityFacts>(billingMock.Object);
        }
        else
        {
            services.AddScoped<IBillingCapabilityFacts>(sp =>
                NewFacts(
                    sp.GetRequiredService<IBillingDbContext>(),
                    sp.GetRequiredService<IDateTimeProvider>()));
        }

        services.AddScoped<IBillingCapacityActions>(sp =>
            new BillingCapacityActions(
                sp.GetRequiredService<IBillingDbContext>(),
                sp.GetRequiredService<IBillingCapabilityFacts>(),
                NewUsage(sp.GetRequiredService<IBillingDbContext>()),
                NewLimits(sp.GetRequiredService<IBillingDbContext>(), sp.GetRequiredService<IDateTimeProvider>())));

        services.AddScoped<
            IRequestHandler<CreateAutomationRuleCommand, Result<Guid>>,
            CreateAutomationRuleCommandHandler>();

        services.AddScoped<
            IRequestHandler<SetAutomationRuleEnabledCommand, Result>,
            SetAutomationRuleEnabledCommandHandler>();

        return services.BuildServiceProvider();
    }

    private async Task<int?> ReadRemainingAsync(Guid accountId, Guid workspaceId, IDateTimeProvider clock)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, null);
        await using var context = _db.CreateOwnerContext(tenant);
        var provider = NewFacts(context, clock);
        var fact = await provider.GetCapabilityAsync(
            accountId, workspaceId, BillingCapabilityCode.AutomationRule, requestedAmount: 1, CancellationToken.None);
        return fact?.Remaining;
    }

    [Fact(DisplayName = "TAC-BI-FLOW-02 - the global ledger index rejects a duplicated logical operation id across scopes")]
    public async Task GlobalLogicalOperationIndex_RejectsDuplicateAcrossScopes()
    {
        var (accountA, ownerA, workspaceA) = await SeedWorkspaceStackAsync();
        var (accountB, _, workspaceB) = await SeedWorkspaceStackAsync();
        var logicalOperationId = Guid.CreateVersion7();

        await SeedLedgerDeltaAsync(accountA, workspaceA, 1, ownerA, logicalOperationId);

        await using var context = _db.CreateOwnerContext(SystemTenant());
        context.FeatureUsageLedger.Add(FeatureUsageLedger.Create(
            accountB,
            workspaceB,
            BillingCapabilityCode.AutomationRule,
            1m,
            ownerA,
            referenceResource: "cross-scope-duplicate",
            note: null,
            DateTimeOffset.UtcNow,
            logicalOperationId));
        var insert = () => context.SaveChangesAsync();
        await insert.Should().ThrowAsync<DbUpdateException>(
            "the global partial unique index on logical_operation_id must reject the duplicate across scopes at the database");
    }

    private async Task SeedWorkspaceFeatureUsageAsync(
        Guid accountId, Guid workspaceId, decimal currentUsage, decimal hardLimit)
    {
        var now = DateTimeOffset.UtcNow;
        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.WorkspaceFeatureUsages.Add(WorkspaceFeatureUsage.Create(
            accountId,
            workspaceId,
            FeatureCode.Create(BillingCapabilityCode.AutomationRule),
            currentUsage,
            hardLimit,
            softLimit: hardLimit,
            now));
        await seed.SaveChangesAsync();
    }

    private async Task<Guid> SeedAdditionalWorkspaceAsync(
        Guid accountId, Guid ownerId, string name, string slug)
    {
        var now = DateTimeOffset.UtcNow;
        var workspace = Workspace.Create(accountId, ownerId, name, slug, now);

        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Workspaces.Add(workspace);
        seed.WorkspaceMembers.Add(WorkspaceMember.Create(accountId, workspace.Id, ownerId, WorkspaceRole.Owner, ownerId, now));
        await seed.SaveChangesAsync();

        await using var grant = _db.CreateOwnerContext(SystemTenant());
        var projection = new AccessGrantProjectionService(grant);
        await projection.SyncWorkspaceMemberGrantAsync(accountId, workspace.Id, ownerId, WorkspaceRole.Owner, now, CancellationToken.None);
        await grant.SaveChangesAsync();

        return workspace.Id;
    }

    private async Task SeedEntitlementAsync(Guid accountId, int limit)
    {
        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Entitlements.Add(Entitlement.Create(
            accountId,
            FeatureCode.Create(BillingCapabilityCode.AutomationRule),
            limit,
            EntitlementSource.Subscription,
            DateTimeOffset.UtcNow));
        await seed.SaveChangesAsync();
    }

    private async Task SeedLedgerDeltaAsync(
        Guid accountId,
        Guid workspaceId,
        decimal delta,
        Guid actorUserId,
        Guid? logicalOperationId = null)
    {
        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.FeatureUsageLedger.Add(FeatureUsageLedger.Create(
            accountId,
            workspaceId,
            BillingCapabilityCode.AutomationRule,
            delta,
            actorUserId,
            referenceResource: "historical-usage",
            note: null,
            DateTimeOffset.UtcNow,
            logicalOperationId ?? Guid.CreateVersion7()));
        await seed.SaveChangesAsync();
    }

    private async Task<(Guid AccountId, Guid OwnerId, Guid WorkspaceId)> SeedWorkspaceStackAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var owner = User.Create($"billing-{Guid.NewGuid():N}@example.com", "Billing Owner", "hashed", now, true);
        owner.ConfirmEmail(owner.Id, now);
        var account = Account.Create("Billing Account", $"billing-{Guid.NewGuid():N}", AccountType.Team, owner.Id, now);
        var workspace = Workspace.Create(account.Id, owner.Id, "Billing WS", $"billing-ws-{Guid.NewGuid():N}", now);

        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Users.Add(owner);
        seed.Accounts.Add(account);
        seed.AccountMembers.Add(AccountMember.Create(account.Id, owner.Id, AccountRole.Owner, owner.Id, now));
        seed.Workspaces.Add(workspace);
        seed.WorkspaceMembers.Add(WorkspaceMember.Create(account.Id, workspace.Id, owner.Id, WorkspaceRole.Owner, owner.Id, now));
        await seed.SaveChangesAsync();

        await using var grant = _db.CreateOwnerContext(SystemTenant());
        var projection = new AccessGrantProjectionService(grant);
        await projection.SyncWorkspaceMemberGrantAsync(account.Id, workspace.Id, owner.Id, WorkspaceRole.Owner, now, CancellationToken.None);
        await grant.SaveChangesAsync();

        return (account.Id, owner.Id, workspace.Id);
    }

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private enum CreateRuleOutcome
    {
        Succeeded,
        GateRejected,
        VersionConflict,
        UniqueConflict,
        CapacityExceeded,
    }

    private sealed record CreateRuleAttempt(CreateRuleOutcome Outcome, string Name, Guid? RuleId);
}