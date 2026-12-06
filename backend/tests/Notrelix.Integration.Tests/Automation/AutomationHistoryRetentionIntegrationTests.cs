using Microsoft.Extensions.DependencyInjection;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.RulesEngine;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Automation;

/// <summary>
/// UC-AUT-J04: the retention sweep runs over the worker connection of the real database and removes only what the
/// rule says: finished runs of a live rule after 400 days, runs of a rule deleted more than 90 days ago, and never a
/// run that is Queued or Running.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AutomationHistoryRetentionIntegrationTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _tenant = null!;

    public AutomationHistoryRetentionIntegrationTests(AppRoleTestContainer fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _tenant = await AppRoleTenants.SeedAsync(_fixture, "history-a@example.com", "Hista", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task ExecuteAsync(string sql, params (string, object)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<HashSet<Guid>> ExecutionIdsAsync()
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT id FROM automation.automation_executions", connection);
        var ids = new HashSet<Guid>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) ids.Add(reader.GetGuid(0));
        return ids;
    }

    private static AutomationRule NewRule(AppRoleTenant tenant, string name)
    {
        var configuration = AutomationConfiguration.Create(
            AutomationTriggerDefinition.Create("ItemCreated", "{}"),
            AutomationActionDefinition.Create("NotifyMember", $$"""{"userId":"{{tenant.User.Id}}"}"""));
        return AutomationRule.Create(tenant.AccountId, tenant.WorkspaceId, name, configuration, tenant.User.Id, DateTimeOffset.UtcNow, tenant.BoardId);
    }

    private AutomationExecution NewExecution(AutomationRule rule, bool finish)
    {
        var execution = AutomationExecution.Create(_tenant.AccountId, _tenant.WorkspaceId, rule.Id, Guid.NewGuid(), DateTimeOffset.UtcNow);
        if (!finish) return execution;
        execution.Start(DateTimeOffset.UtcNow);
        execution.Succeed(DateTimeOffset.UtcNow);
        return execution;
    }

    [Fact]
    public async Task TheSweep_RemovesOnlyWhatTheRetentionSays_AndNeverARunThatIsNotFinished()
    {
        var live = NewRule(_tenant, "live");
        var deletedLongAgo = NewRule(_tenant, "deleted long ago");
        var deletedRecently = NewRule(_tenant, "deleted recently");
        var oldFinished = NewExecution(live, finish: true);
        var recentFinished = NewExecution(live, finish: true);
        var stuckRunning = NewExecution(live, finish: false);
        stuckRunning.Start(DateTimeOffset.UtcNow);
        var oldQueued = NewExecution(live, finish: false);
        var ofLongDeleted = NewExecution(deletedLongAgo, finish: true);
        var ofRecentlyDeleted = NewExecution(deletedRecently, finish: true);

        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var ctx = _fixture.CreateOwnerContext(system))
        {
            ctx.AutomationRules.AddRange(live, deletedLongAgo, deletedRecently);
            await ctx.SaveChangesAsync();
            deletedLongAgo.Remove(_tenant.User.Id, DateTimeOffset.UtcNow);
            deletedRecently.Remove(_tenant.User.Id, DateTimeOffset.UtcNow);
            ctx.AutomationExecutions.AddRange(oldFinished, recentFinished, stuckRunning, oldQueued, ofLongDeleted, ofRecentlyDeleted);
            await ctx.SaveChangesAsync();
        }

        var longAgo = DateTimeOffset.UtcNow.AddDays(-401);
        await ExecuteAsync(
            "UPDATE automation.automation_executions SET created_at = @t, finished_at = @t WHERE id = @id",
            ("t", longAgo), ("id", oldFinished.Id));
        await ExecuteAsync(
            "UPDATE automation.automation_executions SET created_at = @t, finished_at = @f WHERE id = @id",
            ("t", DateTimeOffset.UtcNow.AddDays(-120)), ("f", DateTimeOffset.UtcNow.AddDays(-120)), ("id", recentFinished.Id));
        await ExecuteAsync(
            "UPDATE automation.automation_executions SET created_at = @t WHERE id = ANY(@ids)",
            ("t", DateTimeOffset.UtcNow.AddDays(-500)), ("ids", new[] { stuckRunning.Id, oldQueued.Id }));
        await ExecuteAsync(
            "UPDATE automation.automation_rules SET updated_at = @t WHERE id = @id",
            ("t", DateTimeOffset.UtcNow.AddDays(-91)), ("id", deletedLongAgo.Id));
        await ExecuteAsync(
            "UPDATE automation.automation_rules SET updated_at = @t WHERE id = @id",
            ("t", DateTimeOffset.UtcNow.AddDays(-5)), ("id", deletedRecently.Id));

        // The host's own hourly sweep would race the manual pass below, so it is switched off for this proof.
        using var factory = AppRoleHost.CreateFactory(
            _fixture, _fixture.AppConnectionString, new Dictionary<string, string?> { ["Automation:History:Retention:Enabled"] = "false" });
        await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        var type = typeof(Notrelix.Infrastructure.BackgroundJobs.AutomationHistoryRetentionOptions).Assembly
            .GetType("Notrelix.Infrastructure.BackgroundJobs.AutomationHistoryRetentionSweeper")!;
        var sweeper = scope.ServiceProvider.GetRequiredService(type);
        var removed = await (Task<int>)type.GetMethod("RunOnceAsync")!.Invoke(sweeper, [CancellationToken.None])!;
        // A second pass finds nothing more: the purge is idempotent.
        var again = await (Task<int>)type.GetMethod("RunOnceAsync")!.Invoke(sweeper, [CancellationToken.None])!;

        removed.Should().Be(2, "the run finished 401 days ago and the run of the rule deleted 91 days ago");
        again.Should().Be(0);
        (await ExecutionIdsAsync()).Should().BeEquivalentTo(
            [recentFinished.Id, stuckRunning.Id, oldQueued.Id, ofRecentlyDeleted.Id],
            "a recent run, a run still waiting or running, and the history of a rule deleted 5 days ago stay");
    }
}
