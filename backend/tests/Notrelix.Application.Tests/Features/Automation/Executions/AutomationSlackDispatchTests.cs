using Notrelix.Application.Features.Integrations.Public.SlackMessaging;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Events.Automation;
using Notrelix.Application.Features.Automation.Executions.Services;
using Notrelix.Application.Features.Integrations.Public.Commands;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Executions;

/// <summary>
/// UC-AUT-D09 and UC-INT-F03 at the Automation side: a Slack step is prepared from its rule, sent only through the Integrations
/// operation, and a skipped send ends the run as Skipped (never Failed).
/// </summary>
public sealed class AutomationSlackDispatchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();
    private static readonly Guid ConnectionId = Guid.Parse("6f1c2a3e-0000-4000-8000-000000000001");

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationRule NewSlackRule(TestAutomationDbContext context, string configuration)
    {
        var rule = AutomationRule.Create(
            AccountId, WorkspaceId, "slack rule",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated"),
                AutomationActionDefinition.Create("SlackMessage", configuration)),
            UserId, T0);
        rule.Enable(UserId, T0);
        context.AutomationRules.Add(rule);
        return rule;
    }

    private static async Task<(N8nDispatchRequestedV1 Message, AutomationExecution Run)> QueueRun(TestAutomationDbContext context, AutomationRule rule)
    {
        var run = AutomationExecution.Create(AccountId, WorkspaceId, rule.Id, Guid.CreateVersion7(), T0);
        context.AutomationExecutions.Add(run);
        await context.SaveChangesAsync();
        var message = new N8nDispatchRequestedV1(Guid.CreateVersion7(), run.Id, rule.Id, AccountId, WorkspaceId, T0, Guid.CreateVersion7());
        return (message, run);
    }

    [Fact]
    public async Task AValidSlackStep_IsPreparedWithItsConnectionChannelAndText_AndNeverCallsWebhook()
    {
        using var context = NewContext();
        var rule = NewSlackRule(context,
            $$"""{"connectionId":"{{ConnectionId}}","channel":"#ops","text":"Shipped"}""");
        var (message, _) = await QueueRun(context, rule);
        var slack = new Mock<ISlackMessageActions>();
        var webhooks = new Mock<IN8nWebhookActions>(MockBehavior.Strict);
        var useCase = new N8nDispatchUseCase(context, webhooks.Object, slack.Object, new Clock(T0.AddMinutes(1)));

        var preparation = await useCase.PrepareAttemptAsync(message, default);

        preparation.Outcome.Should().Be(N8nDispatchPrepareOutcome.ReadyForDispatch);
        preparation.Slack.Should().Be(new SlackSendTarget(ConnectionId, "#ops", "Shipped"));
        slack.Verify(s => s.PostMessageAsync(It.IsAny<SlackMessageRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ASkippedSend_EndsTheRunAsSkipped_NotFailed()
    {
        using var context = NewContext();
        var rule = NewSlackRule(context, $$"""{"connectionId":"{{ConnectionId}}","channel":"#ops","text":"Shipped"}""");
        var (message, run) = await QueueRun(context, rule);
        var useCase = new N8nDispatchUseCase(context, Mock.Of<IN8nWebhookActions>(), Mock.Of<ISlackMessageActions>(), new Clock(T0.AddMinutes(1)));
        await useCase.PrepareAttemptAsync(message, default);
        await context.SaveChangesAsync();

        var handled = await useCase.SettleAttemptAsync(
            message, new N8nWebhookDispatchResult(N8nWebhookOutcome.Skipped, "The Slack connection is paused, so the message was not sent."), default);
        await context.SaveChangesAsync();

        handled.Should().BeTrue();
        var settled = await context.AutomationExecutions.SingleAsync(e => e.Id == run.Id);
        settled.Status.Should().Be(AutomationExecutionStatus.Skipped);
        settled.FailureClass.Should().BeNull("a skip is not a failure");
    }
}
