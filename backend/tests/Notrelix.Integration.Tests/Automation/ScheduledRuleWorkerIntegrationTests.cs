using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.Automation.Scheduled;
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
        OrgStack stack, string name, string triggerConfiguration, DateTimeOffset due, bool enabled)
    {
        var configuration = AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ScheduleTrigger", triggerConfiguration),
            AutomationActionDefinition.Create("Webhook", """{"webhookPath":"digest"}"""));
        var rule = AutomationRule.Create(stack.AccountId, stack.WorkspaceId, name, configuration, stack.OwnerId, OrgTreeTestHost.BaseTime);
        if (enabled) rule.Enable(stack.OwnerId, OrgTreeTestHost.BaseTime);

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
            var rule = AutomationRule.Create(
                stack.AccountId, stack.WorkspaceId, "Board rule",
                AutomationConfiguration.Create(
                    AutomationTriggerDefinition.Create("ItemCreated"),
                    AutomationActionDefinition.Create("Webhook", """{"webhookPath":"hook"}""")),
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

    private async Task<AutomationRule> RuleAsync(Guid ruleId)
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        return await probe.AutomationRules.IgnoreQueryFilters().SingleAsync(r => r.Id == ruleId);
    }

    /// <summary>Hands one board fact to its real Automation consumer, then commits what it changed, as the pipeline does.</summary>
    private async Task Deliver(OrgStack stack, Guid boardId, bool archive)
    {
        await using var context = _db.CreateOwnerContext(WorkspaceTenant(stack));
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(OrgTreeTestHost.BaseTime.AddHours(1));
        var lifecycle = new AutomationBoardLifecycle(context, clock.Object, NullLogger<AutomationBoardLifecycle>.Instance);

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

        await context.SaveChangesAsync();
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
