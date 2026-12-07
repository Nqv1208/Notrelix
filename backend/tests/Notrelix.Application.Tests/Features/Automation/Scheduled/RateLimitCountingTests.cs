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
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Scheduled;

/// <summary>
/// The per-rule rate limit: an event-triggered execution counts on its own even when facts share a timestamp; the
/// executions one scheduled occurrence fans out to count as one start, keyed on the occurrence id, never on a timestamp.
/// </summary>
public class RateLimitCountingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 11, 2, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static N8nAutomationRuleEvaluator Evaluator(TestAutomationDbContext context, IIntegrationEventCollector events, int limit)
    {
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.ListActiveItemIdsAsync(
                It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<Guid>());
        return new N8nAutomationRuleEvaluator(context, events, new Clock(T0.AddMinutes(1)),
            Options.Create(new AutomationGuardOptions { MaxExecutionsPerWindow = limit }),
            null, port.Object, null, null, new AutomationRuleStanding(
                new AutomationExecutorAuthority(port.Object), RunnerAccessFixture.For("Owner")));
    }

    private static async Task<AutomationRule> StageWorkspaceEventRuleAsync(TestAutomationDbContext context)
    {
        var rule = AutomationRule.Create(AccountId, WorkspaceId, "Hook",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated", "{}"),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"digest"}""")),
            UserId, T0);
        rule.Enable(UserId, T0);
        context.AutomationRules.Add(rule);
        await context.SaveChangesAsync();
        return rule;
    }

    private static async Task<AutomationRule> StageBoardScheduleAsync(TestAutomationDbContext context, Guid boardId)
    {
        var configuration = AutomationRuleAssembler.Assemble(
            "ScheduleTrigger", """{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}""", boardId,
            [new RuleActionInput("ChangeStatus", $$"""{"optionId":"{{Guid.CreateVersion7()}}"}""")], null);
        var rule = AutomationRule.Create(AccountId, WorkspaceId, "Board digest", configuration, UserId, T0, boardId);
        rule.Enable(UserId, T0);
        context.AutomationRules.Add(rule);
        await context.SaveChangesAsync();
        return rule;
    }

    private static List<Guid> Ids(int count) => Enumerable.Range(0, count).Select(_ => Guid.CreateVersion7()).ToList();

    [Fact]
    public async Task EventExecutions_WithIdenticalTimestamps_EachCount_AndTheLimitHoldsAt60()
    {
        await using var context = NewContext();
        var rule = await StageWorkspaceEventRuleAsync(context);
        var evaluator = Evaluator(context, new IntegrationEventCollector(), limit: 60);

        for (var i = 0; i < 61; i++)
        {
            await evaluator.ExecuteAsync(new AutomationTriggerContext(
                AccountId, WorkspaceId, "ItemCreated", Guid.CreateVersion7(), UserId, Guid.CreateVersion7(), null, T0), CancellationToken.None);
            await context.SaveChangesAsync();
        }

        var executions = await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync();
        executions.Count(e => e.Status != AutomationExecutionStatus.Skipped).Should().Be(60,
            "each shared-timestamp fact counts on its own; the 61st is over the limit");
        executions.Should().Contain(e => e.Status == AutomationExecutionStatus.Skipped && e.Error == AutomationSkipReasons.RateLimited);
    }

    [Fact]
    public async Task OneScheduledOccurrenceFanningOutTo120Items_CountsAsOneStart()
    {
        await using var context = NewContext();
        var rule = await StageBoardScheduleAsync(context, Guid.CreateVersion7());
        var items = Ids(120);
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.ListActiveItemIdsAsync(
                It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid? after, int limit, AutomationPrincipal _, CancellationToken _) =>
                (IReadOnlyList<Guid>)items.Where(id => after is null || id.CompareTo(after.Value) > 0).OrderBy(id => id).Take(limit).ToList());
        var evaluator = new N8nAutomationRuleEvaluator(context, new IntegrationEventCollector(), new Clock(T0.AddMinutes(1)),
            Options.Create(new AutomationGuardOptions { MaxExecutionsPerWindow = 60 }), null, port.Object, null, null,
            new AutomationRuleStanding(new AutomationExecutorAuthority(port.Object), RunnerAccessFixture.For("Owner")));

        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);
        await context.SaveChangesAsync();

        var executions = await context.AutomationExecutions.Where(e => e.RuleId == rule.Id).ToListAsync();
        executions.Should().HaveCount(120, "one occurrence counts as one start, so the fan-out is not throttled at 60");
        executions.Should().NotContain(e => e.Status == AutomationExecutionStatus.Skipped);
    }

    [Fact]
    public async Task TwoScheduledOccurrencesInAWindow_CountAsTwo()
    {
        await using var context = NewContext();
        var rule = await StageBoardScheduleAsync(context, Guid.CreateVersion7());
        var items = Ids(2);
        var port = new Mock<IWorkActionPort>();
        port.Setup(p => p.ListActiveItemIdsAsync(
                It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<AutomationPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid? after, int limit, AutomationPrincipal _, CancellationToken _) =>
                (IReadOnlyList<Guid>)items.Where(id => after is null || id.CompareTo(after.Value) > 0).OrderBy(id => id).Take(limit).ToList());
        var evaluator = new N8nAutomationRuleEvaluator(context, new IntegrationEventCollector(), new Clock(T0.AddMinutes(1)),
            Options.Create(new AutomationGuardOptions { MaxExecutionsPerWindow = 2 }), null, port.Object, null, null,
            new AutomationRuleStanding(new AutomationExecutorAuthority(port.Object), RunnerAccessFixture.For("Owner")));

        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0, CancellationToken.None);
        await context.SaveChangesAsync();
        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0.AddSeconds(10), CancellationToken.None);
        await context.SaveChangesAsync();
        await evaluator.ExecuteScheduledBoardAsync(rule.Id, AccountId, WorkspaceId, Guid.CreateVersion7(), T0.AddSeconds(20), CancellationToken.None);
        await context.SaveChangesAsync();

        var runs = await context.AutomationExecutions.Where(e => e.RuleId == rule.Id && e.Status != AutomationExecutionStatus.Skipped).ToListAsync();
        runs.Should().HaveCount(4, "two occurrences started, the third is at the limit of two");
    }
}
