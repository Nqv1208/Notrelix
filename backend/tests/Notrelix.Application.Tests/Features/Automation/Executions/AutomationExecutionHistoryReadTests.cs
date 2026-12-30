using Notrelix.Application.Features.Integrations.Public.SlackMessaging;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Events.Automation;
using Notrelix.Application.Features.Automation.Executions.Queries.GetAutomationExecutions;
using Notrelix.Application.Features.Automation.Executions.Services;
using Notrelix.Application.Features.Integrations.Public.Commands;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Application.Tests.Features.Automation.Executions;

/// <summary>
/// UC-AUT-J01: the run history of a rule pages newest first (clamped), and what a run keeps as its payload is
/// only identifiers, so reading the history never hands out item data.
/// </summary>
public sealed class AutomationExecutionHistoryReadTests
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
        new(new DbContextOptionsBuilder<TestAutomationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    private static AutomationRule NewRule(TestAutomationDbContext context)
    {
        var rule = AutomationRule.Create(
            AccountId, WorkspaceId, "rule",
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create("ItemCreated"),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"hook"}""")),
            UserId, T0);
        rule.Enable(UserId, T0);
        context.AutomationRules.Add(rule);
        return rule;
    }

    [Fact]
    public async Task TwentyFiveRuns_PageOneOfTwenty_ReturnsTheTwentyNewest_AndPageTwoTheRest()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var ids = new List<Guid>();
        for (var i = 0; i < 25; i++)
        {
            var run = AutomationExecution.Create(AccountId, WorkspaceId, rule.Id, Guid.CreateVersion7(), T0.AddMinutes(i));
            ids.Add(run.Id);
            context.AutomationExecutions.Add(run);
        }

        await context.SaveChangesAsync();
        var handler = new GetAutomationExecutionsQueryHandler(context);

        var first = await handler.Handle(new GetAutomationExecutionsQuery(rule.Id, 1, 20), default);
        var second = await handler.Handle(new GetAutomationExecutionsQuery(rule.Id, 2, 20), default);
        var clamped = await handler.Handle(new GetAutomationExecutionsQuery(rule.Id, 1, 500), default);

        first.Data!.Should().HaveCount(20);
        first.Data!.Select(run => run.CreatedAt).Should().BeInDescendingOrder("newest first");
        second.Data!.Should().HaveCount(5);
        first.Data!.Select(run => run.Id).Concat(second.Data!.Select(run => run.Id))
            .Should().BeEquivalentTo(ids, "every run is on exactly one page");
        clamped.Data!.Should().HaveCount(25, "the page size is clamped to 100, not to what the caller asked");
    }

    [Fact]
    public async Task ASucceededWebhookRun_KeepsOnlyIdentifiersAsItsPayload()
    {
        using var context = NewContext();
        var rule = NewRule(context);
        var run = AutomationExecution.Create(AccountId, WorkspaceId, rule.Id, Guid.CreateVersion7(), T0);
        run.Start(T0);
        context.AutomationExecutions.Add(run);
        await context.SaveChangesAsync();
        var message = new N8nDispatchRequestedV1(
            Guid.CreateVersion7(), run.Id, rule.Id, AccountId, WorkspaceId, T0, Guid.CreateVersion7());
        var useCase = new N8nDispatchUseCase(context, Mock.Of<IN8nWebhookActions>(), Mock.Of<ISlackMessageActions>(), new Clock(T0.AddMinutes(1)));

        await useCase.SettleAttemptAsync(message, new N8nWebhookDispatchResult(N8nWebhookOutcome.Succeeded, null), default);
        await context.SaveChangesAsync();

        var read = await new GetAutomationExecutionsQueryHandler(context)
            .Handle(new GetAutomationExecutionsQuery(rule.Id), default);
        var payload = read.Data!.Single().Payload;
        payload.Should().NotBeNull();
        using var document = JsonDocument.Parse(payload!);
        document.RootElement.EnumerateObject().Select(property => property.Name)
            .Should().BeEquivalentTo("executionId", "ruleId", "accountId", "workspaceId", "correlationId");
        document.RootElement.EnumerateObject()
            .All(property => Guid.TryParse(property.Value.GetString(), out _)).Should().BeTrue("no item data, only ids");
    }
}
