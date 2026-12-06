using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Events.Workspaces;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Infrastructure.Observability.Metrics;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Messaging;

/// <summary>
/// The automation engine's lifecycle and matching rules through the production consumer graph (the in-memory
/// transport, the tenant and dedup filters, the real consumers and the app and worker database logins):
/// a member's standing facts stop the rules that member runs (UC-AUT-E03); a rule that keeps failing is stopped
/// and its runner told once (UC-AUT-E05); a fact starts only the rules of its own workspace whose group filter it
/// meets, once, even when delivered twice (UC-AUT-F01, F02, F03).
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class AutomationEngineLifecycleIntegrationTests : IAsyncLifetime
{
    private const string MovedEndpoint = "notrelix-automation-board-item-moved-v2";
    private const string RemovedEndpoint = "notrelix-automation-workspace-member-removed-v1";
    private const string SuspendedEndpoint = "notrelix-automation-workspace-member-suspended-v1";
    private const string RoleChangedEndpoint = "notrelix-automation-workspace-member-role-changed-v1";

    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public AutomationEngineLifecycleIntegrationTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
        RecordingDeduplicationStore.Reset();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record World(
        Guid AccountId, Guid WorkspaceId, Guid OwnerId, Guid BoardId, Guid GroupOne, Guid GroupTwo, Guid ItemId);

    private async Task<World> SeedWorldAsync()
    {
        var ownerId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var account = Account.Create("Engine Account", $"en-{Guid.NewGuid():N}"[..20], AccountType.Team, ownerId, now);
        var workspace = Workspace.Create(account.Id, ownerId, "Engine WS", $"en-{Guid.NewGuid():N}", now);
        var board = Board.Create(account.Id, workspace.Id, ownerId, "Engine Board", null, now);
        var one = BoardGroup.Create(account.Id, workspace.Id, board.Id, "One", Color.Create("#808080"), FractionalIndex.Create("a0"), ownerId, now);
        var two = BoardGroup.Create(account.Id, workspace.Id, board.Id, "Two", Color.Create("#808081"), FractionalIndex.Create("a1"), ownerId, now);
        var item = BoardItem.CreateRoot(account.Id, workspace.Id, board.Id, one.Id, "Task", FractionalIndex.Create("a0"), ownerId, now);

        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Accounts.Add(account);
        seed.Workspaces.Add(workspace);
        seed.WorkspaceMembers.Add(WorkspaceMember.Create(account.Id, workspace.Id, ownerId, WorkspaceRole.Owner, ownerId, now));
        seed.Boards.Add(board);
        seed.BoardGroups.Add(one);
        seed.BoardGroups.Add(two);
        seed.BoardItems.Add(item);
        await seed.SaveChangesAsync();
        await AccessGrantSeed.WorkspaceMemberAsync(_db, account.Id, workspace.Id, ownerId, WorkspaceRole.Owner);
        return new World(account.Id, workspace.Id, ownerId, board.Id, one.Id, two.Id, item.Id);
    }

    private async Task<Guid> SeedRuleAsync(World world, Guid executor, string trigger, string triggerConfig, bool enabled = true)
    {
        var now = DateTimeOffset.UtcNow;
        var rule = AutomationRule.Create(
            world.AccountId, world.WorkspaceId, $"rule-{Guid.NewGuid():N}"[..14],
            AutomationConfiguration.Create(
                AutomationTriggerDefinition.Create(trigger, triggerConfig),
                AutomationActionDefinition.Create("Webhook", """{"webhookPath":"engine-hook"}""")),
            executor, now);
        if (enabled) rule.Enable(executor, now);
        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.AutomationRules.Add(rule);
        await seed.SaveChangesAsync();
        return rule.Id;
    }

    // ---- UC-AUT-E03 -------------------------------------------------------------------------------------------

    [Fact]
    public async Task MemberStandingFacts_StopOnlyThatRunnersActiveRules_WithTheReason_AndRedeliveryChangesNothing()
    {
        var world = await SeedWorldAsync();
        var other = await SeedWorldAsync();
        Guid removed = Guid.NewGuid(), suspended = Guid.NewGuid(), promoted = Guid.NewGuid(), demoted = Guid.NewGuid();
        var ruleRemoved = await SeedRuleAsync(world, removed, "ItemCreated", "{}");
        var ruleSuspended = await SeedRuleAsync(world, suspended, "ItemCreated", "{}");
        var rulePromoted = await SeedRuleAsync(world, promoted, "ItemCreated", "{}");
        var ruleDemoted = await SeedRuleAsync(world, demoted, "ItemCreated", "{}");
        var ruleOfAnotherWorkspace = await SeedRuleAsync(other, removed, "ItemCreated", "{}");
        var alreadyOff = await SeedRuleAsync(world, removed, "ItemCreated", "{}", enabled: false);

        await using var provider = BuildProvider();
        var hosted = await StartAsync(provider);
        try
        {
            var bus = provider.GetRequiredService<IIntegrationEventBus>();

            var removedFact = new WorkspaceMemberRemovedIntegrationEvent(
                Guid.CreateVersion7(), world.AccountId, world.WorkspaceId, removed, Guid.NewGuid());
            await bus.PublishAsync(removedFact);
            (await WaitForAsync(async () => (await RuleAsync(ruleRemoved)).Status == AutomationRuleStatus.Disabled))
                .Should().BeTrue(await DiagnosticAsync());
            var stopped = await RuleAsync(ruleRemoved);
            stopped.DisabledReason.Should().Be(AutomationExecutorLifecycle.RemovedReason);
            var versionAfterFirstDelivery = stopped.Version;

            // The same fact again: it reaches the dedup filter and changes nothing.
            await bus.PublishAsync(removedFact);
            (await WaitForAsync(() => Task.FromResult(
                RecordingDeduplicationStore.ClaimAttempts(removedFact.EventId, RemovedEndpoint) >= 2))).Should().BeTrue();
            await WaitProcessedAsync(removedFact.EventId, RemovedEndpoint);
            (await RuleAsync(ruleRemoved)).Version.Should().Be(versionAfterFirstDelivery, "a duplicate fact is a no-op");

            (await RuleAsync(ruleSuspended)).IsEnabled.Should().BeTrue("another person's rule is untouched");
            (await RuleAsync(ruleOfAnotherWorkspace)).IsEnabled.Should().BeTrue("the same person's rule in another workspace is untouched");
            (await RuleAsync(alreadyOff)).DisabledReason.Should().BeNull("a rule a person switched off keeps no platform reason");

            var suspendedFact = new WorkspaceMemberSuspendedIntegrationEvent(
                Guid.CreateVersion7(), world.AccountId, world.WorkspaceId, suspended, Guid.NewGuid());
            await bus.PublishAsync(suspendedFact);
            (await WaitForAsync(async () => (await RuleAsync(ruleSuspended)).Status == AutomationRuleStatus.Disabled))
                .Should().BeTrue(await DiagnosticAsync());
            (await RuleAsync(ruleSuspended)).DisabledReason.Should().Be(AutomationExecutorLifecycle.SuspendedReason);

            var promotion = new WorkspaceMemberRoleChangedIntegrationEvent(
                Guid.CreateVersion7(), world.AccountId, world.WorkspaceId, promoted, "Member", "Admin", false, Guid.NewGuid());
            var demotion = new WorkspaceMemberRoleChangedIntegrationEvent(
                Guid.CreateVersion7(), world.AccountId, world.WorkspaceId, demoted, "Admin", "Member", true, Guid.NewGuid());
            await bus.PublishAsync(promotion);
            await bus.PublishAsync(demotion);
            (await WaitForAsync(async () => (await RuleAsync(ruleDemoted)).Status == AutomationRuleStatus.Disabled))
                .Should().BeTrue(await DiagnosticAsync());
            await WaitProcessedAsync(promotion.EventId, RoleChangedEndpoint);
            (await RuleAsync(ruleDemoted)).DisabledReason.Should().Be(AutomationExecutorLifecycle.DemotedReason);
            (await RuleAsync(rulePromoted)).IsEnabled.Should().BeTrue("a promotion never stops a rule");
        }
        finally
        {
            await StopAsync(hosted);
        }
    }

    // ---- UC-AUT-E05 -------------------------------------------------------------------------------------------

    [Fact]
    public async Task FiveFailedRuns_StopTheRule_AndTheRunnerIsToldOnce_EvenWhenTheFactIsDeliveredTwice()
    {
        var world = await SeedWorldAsync();
        var ruleId = await SeedRuleAsync(world, world.OwnerId, "ItemMovedToGroup", $$"""{"groupId":"{{world.GroupTwo}}"}""");
        var failedAt = DateTimeOffset.UtcNow.AddMinutes(1);
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            for (var i = 0; i < 5; i++)
            {
                var execution = AutomationExecution.Create(
                    world.AccountId, world.WorkspaceId, ruleId, Guid.NewGuid(), failedAt.AddSeconds(i));
                execution.Start(failedAt.AddSeconds(i));
                execution.Fail(AutomationFailureClass.TargetRejected, "n8n returned HTTP 400 (provider rejected the request).", failedAt.AddSeconds(i));
                seed.AutomationExecutions.Add(execution);
            }
            await seed.SaveChangesAsync();
        }

        await using var provider = BuildProvider();
        var hosted = await StartAsync(provider);
        try
        {
            var fact = NewMoved(world, world.GroupOne, world.GroupTwo);
            await provider.GetRequiredService<IIntegrationEventBus>().PublishAsync(fact);
            (await WaitForAsync(async () => (await RuleAsync(ruleId)).Status == AutomationRuleStatus.Disabled))
                .Should().BeTrue(await DiagnosticAsync());

            var stopped = await RuleAsync(ruleId);
            stopped.DisabledReason.Should().Contain("consecutive failed executions");
            (await ExecutionCountAsync(ruleId)).Should().Be(5, "a stopped rule starts nothing");
            (await NoticeCountAsync(world.OwnerId)).Should().Be(1, "the runner is told once that the rule stopped");

            await provider.GetRequiredService<IIntegrationEventBus>().PublishAsync(fact);
            (await WaitForAsync(() => Task.FromResult(
                RecordingDeduplicationStore.ClaimAttempts(fact.EventId, MovedEndpoint) >= 2))).Should().BeTrue();
            await WaitProcessedAsync(fact.EventId, MovedEndpoint);
            (await NoticeCountAsync(world.OwnerId)).Should().Be(1, "a redelivered fact does not tell the runner again");
            (await RuleAsync(ruleId)).Version.Should().Be(stopped.Version);
        }
        finally
        {
            await StopAsync(hosted);
        }
    }

    // ---- UC-AUT-F01, F02, F03 ---------------------------------------------------------------------------------

    [Fact]
    public async Task AFact_StartsOnlyTheRulesOfItsOwnWorkspaceWhoseGroupFilterItMeets_OncePerRule()
    {
        var world = await SeedWorldAsync();
        var foreign = await SeedWorldAsync();
        var matching = await SeedRuleAsync(world, world.OwnerId, "ItemMovedToGroup", $$"""{"groupId":"{{world.GroupTwo}}"}""");
        var otherGroup = await SeedRuleAsync(world, world.OwnerId, "ItemMovedToGroup", $$"""{"groupId":"{{world.GroupOne}}"}""");
        var switchedOff = await SeedRuleAsync(world, world.OwnerId, "ItemMovedToGroup", $$"""{"groupId":"{{world.GroupTwo}}"}""", enabled: false);
        var fromFilter = await SeedRuleAsync(world, world.OwnerId, "ItemMovedToGroup", $$"""{"fromGroupId":"{{world.GroupOne}}"}""");
        // The same group id value in another workspace: the rule there must never run for this fact.
        var foreignSameGroup = await SeedRuleAsync(foreign, foreign.OwnerId, "ItemMovedToGroup", $$"""{"groupId":"{{world.GroupTwo}}"}""");
        var foreignFromFilter = await SeedRuleAsync(foreign, foreign.OwnerId, "ItemMovedToGroup", $$"""{"fromGroupId":"{{world.GroupOne}}"}""");

        await using var provider = BuildProvider();
        var hosted = await StartAsync(provider);
        try
        {
            var fact = NewMoved(world, world.GroupOne, world.GroupTwo);
            var bus = provider.GetRequiredService<IIntegrationEventBus>();
            await bus.PublishAsync(fact);
            (await WaitForAsync(async () => await ExecutionCountAsync(matching) == 1 && await ExecutionCountAsync(fromFilter) == 1))
                .Should().BeTrue(await DiagnosticAsync());

            await bus.PublishAsync(fact);
            (await WaitForAsync(() => Task.FromResult(
                RecordingDeduplicationStore.ClaimAttempts(fact.EventId, MovedEndpoint) >= 2))).Should().BeTrue();
            await WaitProcessedAsync(fact.EventId, MovedEndpoint);

            (await ExecutionCountAsync(matching)).Should().Be(1, "a fact delivered twice starts a rule once");
            (await ExecutionCountAsync(fromFilter)).Should().Be(1);
            (await ExecutionCountAsync(otherGroup)).Should().Be(0, "the filter names another group");
            (await ExecutionCountAsync(switchedOff)).Should().Be(0, "a rule that is switched off makes no execution");
            (await ExecutionCountAsync(foreignSameGroup)).Should().Be(0, "a rule of another workspace never matches, even on the same group id");
            (await ExecutionCountAsync(foreignFromFilter)).Should().Be(0);
        }
        finally
        {
            await StopAsync(hosted);
        }
    }

    // ---- harness ----------------------------------------------------------------------------------------------

    private static BoardItemMovedIntegrationEventV2 NewMoved(World world, Guid from, Guid to) =>
        new(Guid.CreateVersion7(), world.AccountId, world.ItemId, world.BoardId, world.WorkspaceId,
            from, to, Revision: 2, Guid.NewGuid(), ActorUserId: world.OwnerId, OccurredAt: DateTimeOffset.UtcNow);

    private static async Task<IHostedService[]> StartAsync(ServiceProvider provider)
    {
        var hosted = provider.GetServices<IHostedService>().ToArray();
        foreach (var service in hosted) await service.StartAsync(CancellationToken.None);
        return hosted;
    }

    private static async Task StopAsync(IHostedService[] hosted)
    {
        foreach (var service in hosted.Reverse()) await service.StopAsync(CancellationToken.None);
    }

    private async Task<AutomationRule> RuleAsync(Guid ruleId)
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        return await probe.AutomationRules.IgnoreQueryFilters().AsNoTracking().SingleAsync(r => r.Id == ruleId);
    }

    private async Task<int> ExecutionCountAsync(Guid ruleId)
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        return await probe.AutomationExecutions.IgnoreQueryFilters().CountAsync(e => e.RuleId == ruleId);
    }

    private async Task<int> NoticeCountAsync(Guid userId)
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        return await probe.NotificationRecipients.IgnoreQueryFilters().CountAsync(n => n.RecipientUserId == userId);
    }

    private async Task WaitProcessedAsync(Guid eventId, string consumer) =>
        (await WaitForAsync(async () =>
        {
            await using var probe = _db.CreateOwnerContext(SystemTenant());
            return await probe.Set<MessagingProcessedEvent>().IgnoreQueryFilters()
                .AnyAsync(p => p.EventId == eventId && p.ConsumerName == consumer && p.Status == "Succeeded");
        })).Should().BeTrue($"the consumer {consumer} settles fact {eventId}");

    private static async Task<bool> WaitForAsync(Func<Task<bool>> predicate, int timeoutSeconds = 30)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTime.UtcNow < deadline)
        {
            if (await predicate()) return true;
            await Task.Delay(200);
        }
        return false;
    }

    private async Task<string> DiagnosticAsync()
    {
        await using var probe = _db.CreateOwnerContext(SystemTenant());
        var processed = await probe.Set<MessagingProcessedEvent>().IgnoreQueryFilters()
            .Select(p => p.ConsumerName + ":" + p.Status + ":" + p.ErrorMessage).ToListAsync();
        return $"processed=[{string.Join(",", processed)}] claims=[{RecordingDeduplicationStore.AllAttemptsSnapshot()}]";
    }

    private ServiceProvider BuildProvider()
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:NotrelixDb"] = _db.ConnectionString,
            ["ConnectionStrings:NotrelixWorkerDb"] = _db.WorkerConnectionString,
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
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var builder = new HostApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        builder.Services.AddSingleton(TimeProvider.System);

        var environment = new Mock<IHostEnvironment>();
        environment.Setup(e => e.EnvironmentName).Returns("Testing");
        builder.Services.AddSingleton(environment.Object);

        // The shipped composition; only the dedup store gains a recording decorator.
        builder.Services.AddInfrastructure(configuration, environment.Object);
        builder.AddApplicationServices();
        builder.Services.Replace(
            ServiceDescriptor.Scoped<IMessageDeduplicationStore>(sp =>
                new RecordingDeduplicationStore(
                    new MessageDeduplicationStore(
                        sp.GetRequiredService<ApplicationDbContext>(),
                        sp.GetRequiredService<Notrelix.Application.Common.Time.IDateTimeProvider>(),
                        sp.GetRequiredService<MetricsService>()))));

        return builder.Services.BuildServiceProvider();
    }

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }
}
