using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Automation.Scheduled;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Infrastructure;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Messaging.Consumers.Automation;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Workspaces.OrgTree;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Automation;

/// <summary>
/// UC-AUT-B05 and UC-AUT-E06 on PostgreSQL with the production composition. A due schedule starts one execution
/// under the worker scope, a second pass starts nothing, a missed occurrence runs at most once, and an archived board
/// pauses its rules until it is unarchived.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class ScheduledRuleWorkerIntegrationTests : IAsyncLifetime
{
    private const string Daily = """{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}""";

    private readonly PostgresTestContainer _db;
    private readonly OrgTreeTestHost _host;
    private DatabaseReset _reset = null!;

    public ScheduledRuleWorkerIntegrationTests(PostgresTestContainer db)
    {
        _db = db;
        _host = new OrgTreeTestHost(db);
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record Schedule(Guid RuleId, DateTimeOffset Due);

    /// <summary>A rule on a schedule, and its job, due at <paramref name="due"/>. Disabled rules are seeded Draft.</summary>
    private async Task<Guid> SeedScheduledRuleAsync(
        OrgStack stack, string name, string triggerConfiguration, DateTimeOffset due, bool enabled, bool stripExecutor = false)
    {
        var configuration = AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ScheduleTrigger", triggerConfiguration),
            AutomationActionDefinition.Create("Webhook", """{"webhookPath":"digest"}"""));
        var rule = AutomationRule.Create(stack.AccountId, stack.WorkspaceId, name, configuration, stack.OwnerId, OrgTreeTestHost.BaseTime);
        if (enabled) rule.Enable(stack.OwnerId, OrgTreeTestHost.BaseTime);
        if (stripExecutor)
            typeof(AutomationRule).GetProperty(nameof(AutomationRule.ExecutorUserId))!.SetValue(rule, null);

        var schedule = ScheduleTriggerConfiguration.Parse(triggerConfiguration).ToDefinition();
        var job = ScheduledJob.Create(stack.AccountId, stack.WorkspaceId, rule.Id, schedule, OrgTreeTestHost.BaseTime, due);
        await _host.WithSystemContextAsync(seed =>
        {
            seed.AutomationRules.Add(rule);
            seed.ScheduledJobs.Add(job);
            return Task.CompletedTask;
        });
        return rule.Id;
    }

    private static ServiceProvider BuildProvider(PostgresTestContainer db)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:NotrelixDb"] = db.ConnectionString,
                ["ConnectionStrings:NotrelixWorkerDb"] = db.WorkerConnectionString,
                ["ConnectionStrings:Redis"] = "localhost:6379,abortConnect=false",
                ["Messaging:Transport"] = "InMemory",
                ["Rls:Enabled"] = "true",
                ["Rls:SetSessionContext"] = "true",
                ["DOTNET_ENVIRONMENT"] = "Testing",
                ["JwtSettings:SecretKey"] = "test-secret-key-at-least-32-characters-long",
                ["JwtSettings:Issuer"] = "notrelix-test",
                ["JwtSettings:Audience"] = "notrelix-test",
                ["JwtSettings:ExpireMinutes"] = "30",
                ["JwtSettings:RefreshTokenExpireDays"] = "7",
            })
            .Build();

        var builder = new HostApplicationBuilder();
        builder.Configuration.AddConfiguration(configuration);
        builder.Services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        builder.Services.AddSingleton(TimeProvider.System);

        var environment = new Mock<IHostEnvironment>();
        environment.Setup(e => e.EnvironmentName).Returns("Testing");
        builder.Services.AddSingleton(environment.Object);
        builder.Services.AddInfrastructure(configuration, environment.Object);
        builder.AddApplicationServices();

        return builder.Services.BuildServiceProvider();
    }

    private async Task<int> RunSchedulerOnceAsync(ServiceProvider provider)
    {
        // A pass runs in its own worker scope, as the hosted loop does (the worker principal, under RLS).
        await using var scope = provider.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ScheduledRuleSweeper>()
            .RunOnceAsync(CancellationToken.None);
    }

    private async Task<List<AutomationExecution>> ExecutionsAsync(Guid ruleId)
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        return await probe.AutomationExecutions.IgnoreQueryFilters().Where(e => e.RuleId == ruleId).ToListAsync();
    }

    private async Task<ScheduledJob> JobAsync(Guid ruleId)
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        return await probe.ScheduledJobs.IgnoreQueryFilters().SingleAsync(j => j.RuleId == ruleId);
    }

    private static DateTimeOffset MicrosecondDue(DateTimeOffset value) =>
        new(value.Ticks - value.Ticks % 10, TimeSpan.Zero);

    [Fact]
    public async Task ADueOccurrence_StartsOneExecution_UnderTheWorkerScope_AndASecondPassStartsNothing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var due = MicrosecondDue(DateTimeOffset.UtcNow.AddMinutes(-5));
        var ruleId = await SeedScheduledRuleAsync(stack, "Digest", Daily, due, enabled: true);
        await using var provider = BuildProvider(_db);

        (await RunSchedulerOnceAsync(provider)).Should().Be(1);
        (await RunSchedulerOnceAsync(provider)).Should().Be(0, "the occurrence moved on when it fired");

        var executions = await ExecutionsAsync(ruleId);
        executions.Should().ContainSingle("one occurrence starts one execution");
        executions[0].TriggerId.Should().Be(ScheduledRuleSweeper.OccurrenceId(ruleId, due),
            "the occurrence's stable id is the trigger id the unique index guards");
        executions[0].WorkspaceId.Should().Be(stack.WorkspaceId, "the rule runs in its own workspace");
        executions[0].RuleVersion.Should().Be(1);

        var job = await JobAsync(ruleId);
        job.NextRunAt.Should().BeAfter(DateTimeOffset.UtcNow, "the job moved to the next occurrence");
        job.LastRunAt.Should().NotBeNull();
    }

    [Fact]
    public async Task ARuleWhoseRunnerIsGone_IsStoppedAndNeverFired()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var due = MicrosecondDue(DateTimeOffset.UtcNow.AddMinutes(-5));
        var ruleId = await SeedScheduledRuleAsync(stack, "Orphaned digest", Daily, due, enabled: true, stripExecutor: true);
        await using var provider = BuildProvider(_db);

        (await RunSchedulerOnceAsync(provider)).Should().Be(0, "a rule that fails the enable checks starts nothing");

        (await ExecutionsAsync(ruleId)).Should().BeEmpty("a rule without a runner never fires");
        var rule = await RuleAsync(ruleId);
        rule.Status.Should().Be(AutomationRuleStatus.Disabled, "the worker stops it visibly");
        rule.DisabledReason.Should().Be("The rule has no executor and cannot run; recreate it.");
        (await JobAsync(ruleId)).NextRunAt.Should().BeAfter(DateTimeOffset.UtcNow,
            "the occurrence is advanced so the rule does not burst when it is looked at again");
    }

    [Fact]
    public async Task MissedOccurrences_RunAtMostOnce_AndSkippedOrDisabledRulesStartNothing()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var missed = MicrosecondDue(DateTimeOffset.UtcNow.AddDays(-3));
        var catchUp = await SeedScheduledRuleAsync(stack, "Catch-up", Daily, missed, enabled: true);
        var skip = await SeedScheduledRuleAsync(stack, "Skip",
            """{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh","missed":"skip"}""", missed, enabled: true);
        var disabled = await SeedScheduledRuleAsync(stack, "Disabled", Daily, missed, enabled: false);
        await using var provider = BuildProvider(_db);

        await RunSchedulerOnceAsync(provider);

        (await ExecutionsAsync(catchUp)).Should().ContainSingle("three days down is one catch-up, not a burst");
        (await ExecutionsAsync(skip)).Should().BeEmpty("the skip policy runs nothing for a missed occurrence");
        (await ExecutionsAsync(disabled)).Should().BeEmpty("a rule that is not Active does not run");
        (await JobAsync(skip)).NextRunAt.Should().BeAfter(DateTimeOffset.UtcNow);
        (await JobAsync(disabled)).NextRunAt.Should().BeAfter(DateTimeOffset.UtcNow,
            "a disabled rule moves on, so enabling it later does not replay the days it was off");
    }

    [Fact]
    public async Task ABoardArchive_PausesItsActiveRules_AndUnarchiveResumesOnlyThose()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var boardId = await _host.SeedBoardAsync(stack, "Archived board");
        var ruleId = Guid.Empty;
        await _host.WithSystemContextAsync(seed =>
        {
            // A board rule moves items to a real group of its board; the enable checks (and so the resume) prove it.
            var group = BoardGroup.Create(stack.AccountId, stack.WorkspaceId, boardId, "Group",
                Color.Create("#0079BF"), FractionalIndex.Create("a0"), stack.OwnerId, OrgTreeTestHost.BaseTime);
            seed.BoardGroups.Add(group);
            var rule = AutomationRule.Create(
                stack.AccountId, stack.WorkspaceId, "Board rule",
                AutomationConfiguration.Create(
                    AutomationTriggerDefinition.Create("ItemCreated"),
                    AutomationActionDefinition.Create(
                        AutomationActionConfigs.Types.MoveItem, $$"""{"targetGroupId":"{{group.Id}}"}""")),
                stack.OwnerId, OrgTreeTestHost.BaseTime, boardId);
            rule.Enable(stack.OwnerId, OrgTreeTestHost.BaseTime);
            ruleId = rule.Id;
            seed.AutomationRules.Add(rule);
            return Task.CompletedTask;
        });

        await Deliver(stack, boardId, archive: true);
        await Deliver(stack, boardId, archive: true);
        var paused = await RuleAsync(ruleId);
        paused.Status.Should().Be(AutomationRuleStatus.Disabled);
        paused.DisabledReason.Should().Be(AutomationRule.BoardArchivedReason);

        await Deliver(stack, boardId, archive: false);
        (await RuleAsync(ruleId)).Status.Should().Be(AutomationRuleStatus.Active, "the rule the archive paused is active again");
    }

    [Fact]
    public async Task ABoardSchedule_ActsOnEachLiveItemOfItsBoard_ExactlyOnce_AndNeverOnAnArchivedOne()
    {
        // UC-AUT-B05: the worker fans a board occurrence out over the board's live items; an archived item is never run.
        var stack = await _host.SeedWorkspaceAsync();
        var boardId = await _host.SeedBoardAsync(stack, "Digest board");
        var due = MicrosecondDue(DateTimeOffset.UtcNow.AddMinutes(-5));
        var ruleId = Guid.Empty;
        await _host.WithSystemContextAsync(seed =>
        {
            var group = BoardGroup.Create(stack.AccountId, stack.WorkspaceId, boardId, "Group",
                Color.Create("#0079BF"), FractionalIndex.Create("a0"), stack.OwnerId, OrgTreeTestHost.BaseTime);
            seed.BoardGroups.Add(group);
            for (var i = 0; i < 3; i++)
            {
                seed.BoardItems.Add(BoardItem.CreateRoot(stack.AccountId, stack.WorkspaceId, boardId, group.Id,
                    $"Live {i}", FractionalIndex.Create($"a{i}"), stack.OwnerId, OrgTreeTestHost.BaseTime));
            }

            var archived = BoardItem.CreateRoot(stack.AccountId, stack.WorkspaceId, boardId, group.Id,
                "Archived", FractionalIndex.Create("a9"), stack.OwnerId, OrgTreeTestHost.BaseTime);
            archived.Archive(stack.OwnerId, OrgTreeTestHost.BaseTime);
            seed.BoardItems.Add(archived);

            var rule = AutomationRule.Create(
                stack.AccountId, stack.WorkspaceId, "Board digest",
                AutomationConfiguration.Create(
                    AutomationTriggerDefinition.Create("ScheduleTrigger", Daily),
                    AutomationActionDefinition.Create(
                        AutomationActionConfigs.Types.MoveItem, $$"""{"targetGroupId":"{{group.Id}}"}""")),
                stack.OwnerId, OrgTreeTestHost.BaseTime, boardId);
            rule.Enable(stack.OwnerId, OrgTreeTestHost.BaseTime);
            ruleId = rule.Id;
            seed.AutomationRules.Add(rule);
            seed.ScheduledJobs.Add(ScheduledJob.Create(stack.AccountId, stack.WorkspaceId, rule.Id,
                ScheduleTriggerConfiguration.Parse(Daily).ToDefinition(), OrgTreeTestHost.BaseTime, due));
            return Task.CompletedTask;
        });
        await using var provider = BuildProvider(_db);

        (await RunSchedulerOnceAsync(provider)).Should().Be(1, "one board occurrence is started");
        (await RunSchedulerOnceAsync(provider)).Should().Be(0, "the occurrence moved on when it fired");

        var executions = (await ExecutionsAsync(ruleId)).Where(e => e.Status != AutomationExecutionStatus.Skipped).ToList();
        executions.Should().HaveCount(3, "one execution per live item, and the archived item is excluded");
        executions.Should().AllSatisfy(e => e.TriggerItemId.Should().NotBeNull());
        executions.Select(e => e.TriggerId).Should().OnlyHaveUniqueItems();
        executions.Select(e => e.TriggerId).Should().AllSatisfy(id =>
            id.Should().NotBe(ScheduledRuleSweeper.OccurrenceId(ruleId, due), "the board occurrence is keyed per item"));
    }

    [Fact]
    public async Task AScheduledOverdueCondition_ActsOnTheOpenOverdueItem_NotOnTheCompletedOne()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var boardId = await _host.SeedBoardAsync(stack, "Overdue board");
        var due = MicrosecondDue(DateTimeOffset.UtcNow.AddMinutes(-5));
        var ruleId = Guid.Empty;
        var openId = Guid.Empty;
        await _host.WithSystemContextAsync(seed =>
        {
            var group = BoardGroup.Create(stack.AccountId, stack.WorkspaceId, boardId, "Group",
                Color.Create("#0079BF"), FractionalIndex.Create("a0"), stack.OwnerId, OrgTreeTestHost.BaseTime);
            seed.BoardGroups.Add(group);
            BoardItem Overdue(string name, string position)
            {
                var item = BoardItem.CreateRoot(stack.AccountId, stack.WorkspaceId, boardId, group.Id,
                    name, FractionalIndex.Create(position), stack.OwnerId, OrgTreeTestHost.BaseTime);
                item.SetTimeline(null, DateTimeOffset.UtcNow.AddDays(-3), stack.OwnerId, OrgTreeTestHost.BaseTime);
                seed.BoardItems.Add(item);
                return item;
            }

            openId = Overdue("Open", "a0").Id;
            Overdue("Done", "a1").Complete(OrgTreeTestHost.BaseTime, stack.OwnerId, OrgTreeTestHost.BaseTime);

            var rule = AutomationRule.Create(
                stack.AccountId, stack.WorkspaceId, "Overdue reminder",
                AutomationRuleAssembler.Assemble(
                    "ScheduleTrigger", Daily, boardId,
                    [new RuleActionInput(AutomationActionConfigs.Types.MoveItem, $$"""{"targetGroupId":"{{group.Id}}"}""")],
                    """{"all":[{"type":"elapsed","since":"due","days":1}]}"""),
                stack.OwnerId, OrgTreeTestHost.BaseTime, boardId);
            rule.Enable(stack.OwnerId, OrgTreeTestHost.BaseTime);
            ruleId = rule.Id;
            seed.AutomationRules.Add(rule);
            seed.ScheduledJobs.Add(ScheduledJob.Create(stack.AccountId, stack.WorkspaceId, rule.Id,
                ScheduleTriggerConfiguration.Parse(Daily).ToDefinition(), OrgTreeTestHost.BaseTime, due));
            return Task.CompletedTask;
        });
        await using var provider = BuildProvider(_db);

        (await RunSchedulerOnceAsync(provider)).Should().Be(1);

        (await ExecutionsAsync(ruleId)).Should().ContainSingle("only the open overdue item is acted on")
            .Which.TriggerItemId.Should().Be(openId);
    }

    private async Task<AutomationRule> RuleAsync(Guid ruleId)
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        return await probe.AutomationRules.IgnoreQueryFilters().SingleAsync(r => r.Id == ruleId);
    }

    /// <summary>
    /// Hands one board fact to its real Automation consumer, as the pipeline does: the consumer's effect and its
    /// commit share one transaction on the shared context, with RLS applied, so the runner check reads Work data
    /// inside the open data session.
    /// </summary>
    private async Task Deliver(OrgStack stack, Guid boardId, bool archive)
    {
        await using var provider = BuildProvider(_db);
        await using var scope = provider.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // A board event is a system operation over the event's workspace, as the sweeper runs its own work.
        using var system = new SystemContextScope(
            scope.ServiceProvider.GetRequiredService<ICurrentTenantContext>(),
            NullLogger.Instance,
            "board-archive-delivery",
            new SystemOperationReason("Automation", "Deliver a board archive fact to its rules"));
        await using var transaction = await db.Database.BeginTransactionAsync();
        await scope.ServiceProvider.GetRequiredService<IRlsSessionContext>().ApplyAsync(CancellationToken.None);
        var lifecycle = scope.ServiceProvider.GetRequiredService<AutomationBoardLifecycle>();

        if (archive)
        {
            var message = new BoardArchivedIntegrationEvent(Guid.NewGuid(), stack.AccountId, boardId, stack.WorkspaceId, Guid.NewGuid());
            await new BoardArchivedAutomationConsumer(lifecycle).Consume(ConsumeContextFor(message));
        }
        else
        {
            var message = new BoardUnarchivedIntegrationEvent(Guid.NewGuid(), stack.AccountId, boardId, stack.WorkspaceId, Guid.NewGuid());
            await new BoardUnarchivedAutomationConsumer(lifecycle).Consume(ConsumeContextFor(message));
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static ConsumeContext<T> ConsumeContextFor<T>(T message) where T : class
    {
        var consume = new Mock<ConsumeContext<T>>();
        consume.SetupGet(c => c.Message).Returns(message);
        consume.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return consume.Object;
    }

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private static ICurrentTenantContext WorkspaceTenant(OrgStack stack)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(stack.AccountId, stack.WorkspaceId, stack.OwnerId);
        return tenant;
    }
}
