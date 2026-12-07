using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Tests.Features.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Scheduled;

/// <summary>UC-AUT-E06: an archived board pauses its Active rules; unarchive resumes exactly those.</summary>
public class AutomationBoardLifecycleTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationBoardLifecycle Lifecycle(TestAutomationDbContext context) =>
        new(context, new Clock(T0.AddHours(1)), NullLogger<AutomationBoardLifecycle>.Instance);

    private static AutomationRule BoardRule(TestAutomationDbContext context, Guid boardId, string name)
    {
        var rule = AutomationRule.Create(
            AccountId, WorkspaceId, name,
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated"),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"hook"}""")),
            UserId, T0, boardId);
        rule.Enable(UserId, T0);
        context.AutomationRules.Add(rule);
        return rule;
    }

    private static async Task<AutomationRule> ReloadAsync(TestAutomationDbContext context, AutomationRule rule)
    {
        await context.SaveChangesAsync();
        return await context.AutomationRules.AsNoTracking().FirstAsync(r => r.Id == rule.Id);
    }

    [Fact]
    public async Task Archive_PausesTheBoardsActiveRules_AndOnlyThose()
    {
        await using var context = NewContext();
        var board = Guid.NewGuid();
        var active = BoardRule(context, board, "active");
        await context.SaveChangesAsync();
        var otherBoard = BoardRule(context, Guid.NewGuid(), "other board");
        await context.SaveChangesAsync();

        await Lifecycle(context).OnBoardArchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);

        var paused = await ReloadAsync(context, active);
        paused.Status.Should().Be(AutomationRuleStatus.Disabled);
        paused.DisabledReason.Should().Be(AutomationRule.BoardArchivedReason);
        (await ReloadAsync(context, otherBoard)).Status.Should().Be(AutomationRuleStatus.Active);
    }

    [Fact]
    public async Task Archive_IsIdempotent_OnARedeliveredFact()
    {
        await using var context = NewContext();
        var board = Guid.NewGuid();
        var rule = BoardRule(context, board, "active");
        await context.SaveChangesAsync();

        await Lifecycle(context).OnBoardArchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);
        var pausedAt = (await ReloadAsync(context, rule)).UpdatedAt;
        await Lifecycle(context).OnBoardArchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);

        var reloaded = await ReloadAsync(context, rule);
        reloaded.Status.Should().Be(AutomationRuleStatus.Disabled);
        reloaded.UpdatedAt.Should().Be(pausedAt, "the redelivered fact finds nothing Active and changes nothing");
    }

    [Fact]
    public async Task Unarchive_ResumesOnlyTheRulesTheArchivePaused()
    {
        await using var context = NewContext();
        var board = Guid.NewGuid();
        var paused = BoardRule(context, board, "active at the archive");
        var personStopped = BoardRule(context, board, "stopped by a person before the archive");
        var failing = BoardRule(context, board, "stopped by failures before the archive");
        await context.SaveChangesAsync();
        personStopped.Disable(UserId, T0.AddMinutes(30));
        failing.DisableAutomatically("Disabled after 3 consecutive failed executions.", T0.AddMinutes(30));
        await context.SaveChangesAsync();

        await Lifecycle(context).OnBoardArchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);
        await context.SaveChangesAsync();
        (await ReloadAsync(context, paused)).DisabledReason.Should().Be(AutomationRule.BoardArchivedReason);

        await Lifecycle(context).OnBoardUnarchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);

        (await ReloadAsync(context, paused)).Status.Should().Be(AutomationRuleStatus.Active);
        var person = await ReloadAsync(context, personStopped);
        person.Status.Should().Be(AutomationRuleStatus.Disabled);
        person.DisabledReason.Should().BeNull();
        (await ReloadAsync(context, failing)).DisabledReason.Should().Be("Disabled after 3 consecutive failed executions.");
    }

    [Fact]
    public async Task Unarchive_IsIdempotent_AndLeavesAnAlreadyResumedRuleAlone()
    {
        await using var context = NewContext();
        var board = Guid.NewGuid();
        var rule = BoardRule(context, board, "paused");
        await context.SaveChangesAsync();
        await Lifecycle(context).OnBoardArchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);
        await Lifecycle(context).OnBoardUnarchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);
        var resumedAt = (await ReloadAsync(context, rule)).UpdatedAt;

        await Lifecycle(context).OnBoardUnarchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);

        var reloaded = await ReloadAsync(context, rule);
        reloaded.Status.Should().Be(AutomationRuleStatus.Active);
        reloaded.UpdatedAt.Should().Be(resumedAt);
    }

    [Fact]
    public async Task APausedRule_ThatWasRemovedMeanwhile_IsNotResumed()
    {
        await using var context = NewContext();
        var board = Guid.NewGuid();
        var rule = BoardRule(context, board, "paused");
        await context.SaveChangesAsync();
        await Lifecycle(context).OnBoardArchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);
        var tracked = await context.AutomationRules.FirstAsync(r => r.Id == rule.Id);
        tracked.Remove(UserId, T0.AddHours(2));

        await Lifecycle(context).OnBoardUnarchivedAsync(AccountId, WorkspaceId, board, CancellationToken.None);

        (await ReloadAsync(context, rule)).Status.Should().Be(AutomationRuleStatus.Archived);
    }
}
