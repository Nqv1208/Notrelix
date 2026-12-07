using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Features.Automation;
using Notrelix.Application.Features.Automation.Events;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Tests.Features.Automation.Executions;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;

namespace Notrelix.Application.Tests.Features.Automation.Scheduled;

/// <summary>
/// UC-AUT-B05: a board-scoped scheduled rule fires once per occurrence and acts on each live item of its board that
/// matches the rule's conditions at fire time. One execution per (rule, occurrence, item); items beyond the cap are not run.
/// </summary>
public class ScheduledBoardRuleTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 11, 2, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid BoardId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid WantedStatus = Guid.CreateVersion7();
    private static readonly Guid OtherStatus = Guid.CreateVersion7();
    private static readonly Guid TargetOption = Guid.CreateVersion7();

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static async Task<AutomationRule> StageBoardScheduleAsync(TestAutomationDbContext context, string? conditions = null, Guid? boardId = null)
    {
        var configuration = AutomationRuleAssembler.Assemble(
            "ScheduleTrigger",
            """{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}""",
            boardId ?? BoardId,
            [new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{TargetOption}}"}""")],
            conditions);
        var rule = AutomationRule.Create(AccountId, WorkspaceId, "Board digest", configuration, UserId, T0, boardId ?? BoardId);
        rule.Enable(UserId, T0);
        context.AutomationRules.Add(rule);
        await context.SaveChangesAsync();
        return rule;
    }

    /// <summary>A Work port over a board with these live items; each item's status option comes from <paramref name="statuses"/>.</summary>
    private static Mock<IWorkActionPort> Port(IReadOnlyList<Guid> items, IReadOnlyDictionary<Guid, Guid>? statuses = null)
    {
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.ListActiveItemIdsAsync(
                It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid? after, int limit, AutomationPrincipal _, CancellationToken _) =>
                (IReadOnlyList<Guid>)items.Where(id => after is null || id.CompareTo(after.Value) > 0)
                    .OrderBy(id => id).Take(limit).ToList());
        port.Setup(p => p.GetItemFactsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid itemId, Guid _, AutomationPrincipal _, CancellationToken _) =>
                new WorkActionItemFacts(Guid.NewGuid(), statuses is not null && statuses.TryGetValue(itemId, out var status) ? status : WantedStatus,
                    "Task", new Dictionary<Guid, string>()));
        return port;
    }

    private static AutomationRuleStanding Standing(Mock<IWorkActionPort> port) =>
        new(new AutomationExecutorAuthority(port.Object), RunnerAccessFixture.For("Owner"));

    private static N8nAutomationRuleEvaluator Evaluator(
        TestAutomationDbContext context, IIntegrationEventCollector events, Mock<IWorkActionPort> port, int windowLimit = 10_000) =>
        new(context, events, new Clock(T0.AddMinutes(1)),
            Options.Create(new AutomationGuardOptions { MaxExecutionsPerWindow = windowLimit }),
            null, port.Object, null, null, Standing(port));

    private static async Task<List<AutomationExecution>> RunsAsync(TestAutomationDbContext context, Guid ruleId)
    {
        await context.SaveChangesAsync();
        return await context.AutomationExecutions.Where(e => e.RuleId == ruleId && e.Status != AutomationExecutionStatus.Skipped).ToListAsync();
    }

    private static List<Guid> Ids(int count) => Enumerable.Range(0, count).Select(_ => Guid.CreateVersion7()).ToList();

    [Fact]
    public async Task ThreeMatchingItems_StartThreeExecutions_EachOnItsOwnDerivedTriggerId_AndARerunAddsNothing()
    {
        await using var context = NewContext();
        var rule = await StageBoardScheduleAsync(context);
        var items = Ids(3);
        var occurrence = Guid.CreateVersion7();
        var events = new IntegrationEventCollector();
        var evaluator = Evaluator(context, events, Port(items));

        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, occurrence, T0, CancellationToken.None);
        await context.SaveChangesAsync();
        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, occurrence, T0, CancellationToken.None);

        var runs = await RunsAsync(context, rule.Id);
        runs.Should().HaveCount(3, "one execution per matching item, and a rerun of the occurrence starts none");
        runs.Select(r => r.TriggerId).Should().BeEquivalentTo(
            items.Select(item => N8nAutomationRuleEvaluator.ScheduledItemTriggerId(occurrence, item)));
        runs.Select(r => r.TriggerItemId).Should().BeEquivalentTo(items.Cast<Guid?>());
        events.CapturePending().Events.OfType<Notrelix.Application.Events.Automation.AutomationMoveItemRequestedV1>()
            .Should().HaveCount(3, "each item runs through the same dispatch an event-triggered board rule uses");
    }

    [Fact]
    public async Task ACapPlusOne_StartsTheCap_AndOneItemCapSkippedRecord()
    {
        await using var context = NewContext();
        var rule = await StageBoardScheduleAsync(context);
        var items = Ids(N8nAutomationRuleEvaluator.MaxItemsPerScheduledOccurrence + 1);
        var occurrence = Guid.CreateVersion7();
        var evaluator = Evaluator(context, new IntegrationEventCollector(), Port(items));

        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, occurrence, T0, CancellationToken.None);
        await context.SaveChangesAsync();
        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, occurrence, T0, CancellationToken.None);

        var runs = await RunsAsync(context, rule.Id);
        runs.Should().HaveCount(N8nAutomationRuleEvaluator.MaxItemsPerScheduledOccurrence);
        var skipped = await context.AutomationExecutions.Where(e => e.RuleId == rule.Id && e.Status == AutomationExecutionStatus.Skipped).ToListAsync();
        skipped.Should().ContainSingle("the cap is told once for the occurrence, also on a rerun")
            .Which.Error.Should().Be(AutomationSkipReasons.ItemCapReached);
    }

    [Fact]
    public async Task ConditionsDecideWhichItemsRun_AndAnItemThatDoesNotMatchLeavesNoRecord()
    {
        await using var context = NewContext();
        var condition = $$"""{"all":[{"type":"status","optionId":"{{WantedStatus}}"}]}""";
        var rule = await StageBoardScheduleAsync(context, condition);
        var items = Ids(3);
        var statuses = new Dictionary<Guid, Guid> { [items[0]] = WantedStatus, [items[1]] = OtherStatus, [items[2]] = WantedStatus };
        var evaluator = Evaluator(context, new IntegrationEventCollector(), Port(items, statuses));

        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);
        await context.SaveChangesAsync();

        var all = await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync();
        all.Select(e => e.TriggerItemId).Should().BeEquivalentTo(new Guid?[] { items[0], items[2] },
            "only the matching items run, and the non-matching one leaves no skipped record");
    }

    [Fact]
    public async Task AnotherWorkspacesRule_IsNeverRunByThisOccurrence()
    {
        await using var context = NewContext();
        var rule = await StageBoardScheduleAsync(context);
        var port = Port(Ids(2));
        var evaluator = Evaluator(context, new IntegrationEventCollector(), port);

        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, Guid.CreateVersion7(), Guid.CreateVersion7(), T0, CancellationToken.None);

        (await RunsAsync(context, rule.Id)).Should().BeEmpty("the rule belongs to another workspace");
        port.Verify(p => p.ListActiveItemIdsAsync(
            It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ARunnerWhoNoLongerEditsTheBoard_IsNotFired_AndTheRuleIsSwitchedOff()
    {
        await using var context = NewContext();
        var rule = await StageBoardScheduleAsync(context);
        var port = Port(Ids(2));
        port.Setup(p => p.EnsureBoardGroupAsync(BoardId, null, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException());
        var evaluator = Evaluator(context, new IntegrationEventCollector(), port);

        var stop = await Standing(port).FindStopReasonAsync(rule, CancellationToken.None);
        stop.Should().Be(AutomationRuleStanding.RunnerNoLongerPermittedReason);
        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);

        (await RunsAsync(context, rule.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task AScanCapPlusN_WithNoMatches_StopsAtTheScanCap_AndRecordsTheSkip()
    {
        await using var context = NewContext();
        var condition = $$"""{"all":[{"type":"status","optionId":"{{WantedStatus}}"}]}""";
        var rule = await StageBoardScheduleAsync(context, condition);
        var items = Ids(N8nAutomationRuleEvaluator.MaxItemsScannedPerScheduledOccurrence + 5);
        var statuses = items.ToDictionary(id => id, _ => OtherStatus);
        var port = Port(items, statuses);
        var occurrence = Guid.CreateVersion7();
        var evaluator = Evaluator(context, new IntegrationEventCollector(), port);

        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, occurrence, T0, CancellationToken.None);
        await context.SaveChangesAsync();
        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, occurrence, T0, CancellationToken.None);

        port.Verify(p => p.GetItemFactsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()),
            Times.Exactly(N8nAutomationRuleEvaluator.MaxItemsScannedPerScheduledOccurrence * 2),
            "the occurrence reads no item beyond the scan cap, on the first pass and on the rerun");
        (await RunsAsync(context, rule.Id)).Should().BeEmpty("nothing matched");
        var skipped = await context.AutomationExecutions.Where(e => e.RuleId == rule.Id && e.Status == AutomationExecutionStatus.Skipped).ToListAsync();
        skipped.Should().ContainSingle("the scan cap is told once for the occurrence")
            .Which.Error.Should().Be(AutomationSkipReasons.ItemCapReached);
    }

    [Fact]
    public async Task ABoardTheRunnerCannotLocate_IsNotFired_AndTheRuleIsDisabledWithThatReason()
    {
        await using var context = NewContext();
        var rule = await StageBoardScheduleAsync(context);
        var port = Port(Ids(2));
        port.Setup(p => p.EnsureBoardGroupAsync(BoardId, null, It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("Board", BoardId));
        var evaluator = Evaluator(context, new IntegrationEventCollector(), port);

        (await Standing(port).FindStopReasonAsync(rule, CancellationToken.None))
            .Should().Be(AutomationRuleStanding.BoardNoLongerReachableReason);
        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);
        await context.SaveChangesAsync();

        (await RunsAsync(context, rule.Id)).Should().BeEmpty();
        var stored = await context.AutomationRules.AsNoTracking().SingleAsync(r => r.Id == rule.Id);
        stored.Status.Should().Be(AutomationRuleStatus.Disabled);
        stored.DisabledReason.Should().Be(AutomationRuleStanding.BoardNoLongerReachableReason);
    }

    [Fact]
    public async Task OneOccurrenceFanningOutToManyItems_CountsAsOneStart_AgainstTheRateLimit()
    {
        await using var context = NewContext();
        var rule = await StageBoardScheduleAsync(context);
        var items = Ids(120);
        var evaluator = Evaluator(context, new IntegrationEventCollector(), Port(items), windowLimit: 60);

        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);

        (await RunsAsync(context, rule.Id)).Should().HaveCount(120, "the fan-out is bounded by the item caps, not the rate limit");
        (await context.AutomationExecutions.Where(e => e.RuleId == rule.Id && e.Status == AutomationExecutionStatus.Skipped).ToListAsync())
            .Should().BeEmpty("no rate-limited record for one occurrence");
    }

    [Fact]
    public async Task ASecondOccurrenceInTheSameWindow_CountsNormally_AgainstTheRateLimit()
    {
        await using var context = NewContext();
        var rule = await StageBoardScheduleAsync(context);
        var evaluator = Evaluator(context, new IntegrationEventCollector(), Port(Ids(3)), windowLimit: 2);
        var first = T0;
        var second = T0.AddSeconds(10);
        var third = T0.AddSeconds(20);

        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), first, CancellationToken.None);
        await context.SaveChangesAsync();
        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), second, CancellationToken.None);
        await context.SaveChangesAsync();
        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), third, CancellationToken.None);
        await context.SaveChangesAsync();

        (await RunsAsync(context, rule.Id)).Should().HaveCount(6, "two occurrences started; the third is at the limit of two starts");
        (await context.AutomationExecutions.Where(e => e.RuleId == rule.Id && e.Status == AutomationExecutionStatus.Skipped).ToListAsync())
            .Should().ContainSingle().Which.Error.Should().Be(AutomationSkipReasons.RateLimited);
    }
}
