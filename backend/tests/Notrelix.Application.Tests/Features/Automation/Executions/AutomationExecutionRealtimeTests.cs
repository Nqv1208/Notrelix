using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Realtime.Gateway;
using Notrelix.Application.EventMappers.Automation;
using Notrelix.Application.Events.Automation;
using Notrelix.Application.Features.Automation.Realtime;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Executions;

/// <summary>
/// UC-AUT-L01: a run's state change reaches the open run log. The lifecycle fact maps to one change kind, and the frame goes to
/// the Board stream of the rule's Board as a notify-only frame; a rule without a Board sends nothing and nothing carries text.
/// </summary>
public sealed class AutomationExecutionRealtimeTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid WorkspaceId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();

    private static TestAutomationDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TestAutomationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationRule NewRule(TestAutomationDbContext context, Guid? boardId)
    {
        var rule = AutomationRule.Create(
            AccountId, WorkspaceId, "rule",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated"),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"hook"}""")),
            UserId, T0, boardId);
        context.AutomationRules.Add(rule);
        return rule;
    }

    private static AutomationExecution Run(AutomationRule rule) =>
        AutomationExecution.Create(AccountId, WorkspaceId, rule.Id, Guid.CreateVersion7(), T0);

    private static IReadOnlyList<string> Changes(AutomationExecution run)
    {
        var mapper = new AutomationExecutionEventMapper();
        return run.DomainEvents
            .SelectMany(e => mapper.Map(e))
            .Select(m => m.IntegrationEvent)
            .OfType<AutomationExecutionChangedV1>()
            .Select(m => m.Change)
            .ToList();
    }

    [Fact]
    public void OnlyASuccessfulRun_AlsoSaysItSucceeded()
    {
        var succeeded = new Notrelix.Domain.Automation.Executions.Events.AutomationExecutionSucceededDomainEvent(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), T0);

        var fact = new AutomationExecutionEventMapper().Map(succeeded).Select(m => m.IntegrationEvent)
            .OfType<AutomationExecutionSucceededV1>().Should().ContainSingle().Subject;

        fact.ExecutionId.Should().Be(succeeded.ExecutionId);
        fact.OccurredAt.Should().Be(T0);
    }

    [Fact]
    public void ARunsLifecycle_MapsToStarted_StepUpdated_AndOneFinishedKind()
    {
        using var context = NewContext();
        var rule = NewRule(context, Guid.CreateVersion7());

        var succeeded = Run(rule);
        succeeded.Start(T0.AddSeconds(1));
        succeeded.Succeed(T0.AddSeconds(2));
        Changes(succeeded).Should().Equal("started", "step-updated", "completed");

        var failed = Run(rule);
        failed.Start(T0.AddSeconds(1));
        failed.Fail(AutomationFailureClass.TargetRejected, "the secret hook said no", T0.AddSeconds(2));
        Changes(failed).Should().Equal("started", "step-updated", "failed");

        var skipped = Run(rule);
        skipped.Start(T0.AddSeconds(1));
        skipped.Skip("connection paused", T0.AddSeconds(2));
        Changes(skipped).Should().Equal("started", "step-updated", "completed");

        var cancelled = Run(rule);
        cancelled.CancelBeforeStart(UserId, T0.AddSeconds(1));
        Changes(cancelled).Should().Equal("started", "completed");
    }

    [Fact]
    public async Task TheFrame_GoesToTheBoardStreamOfTheRulesBoard_AndCarriesNoPayloadOrText()
    {
        using var context = NewContext();
        var boardId = Guid.CreateVersion7();
        var rule = NewRule(context, boardId);
        var run = Run(rule);
        run.Start(T0.AddSeconds(1));
        run.Fail(AutomationFailureClass.TargetRejected, "the secret hook said no", T0.AddSeconds(2));
        await context.SaveChangesAsync();
        var fact = (AutomationExecutionChangedV1)new AutomationExecutionEventMapper().Map(run.DomainEvents.Last())[0].IntegrationEvent;

        var frame = await new AutomationExecutionRealtime(context).FrameAsync(fact, CancellationToken.None);

        frame.Should().NotBeNull();
        frame!.TopicNamespace.Should().Be("board");
        frame.ResourceId.Should().Be(boardId);
        frame.StreamKey.Should().Be(new RealtimeScope(RealtimeScopeKind.Board, boardId).StreamKey);
        frame.ChangeKind.Should().Be("automation.execution.failed");
        frame.WorkspaceId.Should().Be(WorkspaceId);
        frame.Payload.GetRawText().Should().Be("{}");
        frame.ToString().Should().NotContain("secret");
    }

    [Fact]
    public async Task ARuleOfNoBoard_AndARuleOfAnotherWorkspace_SendNothing()
    {
        using var context = NewContext();
        var workspaceRule = NewRule(context, null);
        var boardRule = NewRule(context, Guid.CreateVersion7());
        await context.SaveChangesAsync();
        var realtime = new AutomationExecutionRealtime(context);

        AutomationExecutionChangedV1 Fact(Guid ruleId, Guid workspaceId) =>
            new(Guid.CreateVersion7(), AccountId, workspaceId, Guid.CreateVersion7(), ruleId, "completed", Guid.CreateVersion7(), OccurredAt: T0);

        (await realtime.FrameAsync(Fact(workspaceRule.Id, WorkspaceId), CancellationToken.None)).Should().BeNull();
        (await realtime.FrameAsync(Fact(boardRule.Id, Guid.CreateVersion7()), CancellationToken.None)).Should().BeNull();
        (await realtime.FrameAsync(Fact(Guid.CreateVersion7(), WorkspaceId), CancellationToken.None)).Should().BeNull();
    }
}
