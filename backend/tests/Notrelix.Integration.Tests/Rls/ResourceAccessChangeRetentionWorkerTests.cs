using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notrelix.Domain.Governance.AccessChanges;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The Board access-change retention sweep on the real stack. Over the worker connection: changes older than the
/// retention go, oldest first, in batches capped per pass; newer changes stay; a pass that deletes nothing writes no
/// audit entry. Under the application role the table cannot be deleted from directly.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class ResourceAccessChangeRetentionWorkerTests : IAsyncLifetime
{
    private const string AuditAction = "AccessChangeLogPruned";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;

    public ResourceAccessChangeRetentionWorkerTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "access-log-retention@example.com", "Logr", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<string> OwnerScalarAsync(string sql)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? "";
    }

    /// <summary>Seeds <paramref name="old"/> changes 100 days back and <paramref name="recent"/> changes 10 days back.</summary>
    private async Task SeedAsync(int old, int recent)
    {
        var now = DateTimeOffset.UtcNow;
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using var owner = _fixture.CreateOwnerContext(system);
        for (var i = 0; i < old + recent; i++)
        {
            var at = i < old ? now.AddDays(-100).AddMinutes(i) : now.AddDays(-10).AddMinutes(i);
            owner.ResourceAccessChanges.Add(ResourceAccessChange.Record(
                _a.AccountId, _a.WorkspaceId, ResourceKind.Create("work-management.board"), _a.BoardId,
                ResourceAccessChangeKind.Added, _a.User.Id, "User", _a.User.Id, null, "viewer", at));
        }
        await owner.SaveChangesAsync();
    }

    private async Task<int> RunPassAsync(params (string Key, string Value)[] overrides)
    {
        // The hosted loop would sweep at host start and race the pass below, so it is switched off here.
        var config = new Dictionary<string, string?> { [ResourceAccessChangeRetentionOptions.SectionName + ":Enabled"] = "false" };
        foreach (var (key, value) in overrides)
            config[ResourceAccessChangeRetentionOptions.SectionName + ":" + key] = value;

        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, config);
        await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        // The sweeper is internal to Infrastructure; the notification retention test reaches it the same way.
        var type = typeof(ResourceAccessChangeRetentionOptions).Assembly
            .GetType("Notrelix.Infrastructure.BackgroundJobs.ResourceAccessChangeRetentionSweeper")!;
        var sweeper = scope.ServiceProvider.GetRequiredService(type);
        return await (Task<int>)type.GetMethod("RunOnceAsync")!.Invoke(sweeper, [CancellationToken.None])!;
    }

    [Fact]
    public async Task OldChangesGo_OldestFirstInCappedBatches_RecentChangesStay_AndOnlyDeletingPassesAudit()
    {
        await SeedAsync(old: 5, recent: 2);

        // Two batches of two per pass: the first pass reaches its cap with 4 of the 5 old rows left.
        (await RunPassAsync(("BatchSize", "2"), ("MaxBatchesPerRun", "2"))).Should().Be(4, "the per-run cap bounds the pass");
        (await OwnerScalarAsync("SELECT count(*) FROM governance.resource_access_changes")).Should().Be("3");

        (await RunPassAsync(("BatchSize", "2"), ("MaxBatchesPerRun", "2"))).Should().Be(1, "the last old row goes in a partial batch");
        (await OwnerScalarAsync("SELECT count(*) FROM governance.resource_access_changes")).Should().Be("2", "the two recent changes stay");

        (await RunPassAsync(("BatchSize", "2"), ("MaxBatchesPerRun", "2"))).Should().Be(0, "a pass with nothing to delete does nothing");
        (await OwnerScalarAsync($"SELECT count(*) FROM audit.audit_logs WHERE action = '{AuditAction}'"))
            .Should().Be("2", "one entry per workspace per pass that deleted rows, none for the empty pass");
        (await OwnerScalarAsync($"SELECT count(*) FROM audit.audit_logs WHERE action = '{AuditAction}' AND workspace_id = '{_a.WorkspaceId}'"))
            .Should().Be("2", "the entry sits in the workspace's own audit log, where its Owner and Admin read it");
        (await OwnerScalarAsync($"SELECT COALESCE(SUM((metadata_json->>'rowsDeleted')::int), 0) FROM audit.audit_logs WHERE action = '{AuditAction}'"))
            .Should().Be("5");
    }

    [Fact]
    public async Task EachWorkspaceThatLostRowsGetsItsOwnEntry_InItsOwnAuditLog()
    {
        var other = await AppRoleTenants.SeedAsync(_fixture, "access-log-retention-b@example.com", "logr-b", "hash");
        await SeedAsync(old: 3, recent: 0);
        var system = new FakeCurrentTenantContext();
        system.SetSystem();
        await using (var owner = _fixture.CreateOwnerContext(system))
        {
            owner.ResourceAccessChanges.Add(ResourceAccessChange.Record(
                other.AccountId, other.WorkspaceId, ResourceKind.Create("work-management.board"), other.BoardId,
                ResourceAccessChangeKind.Added, other.User.Id, "User", other.User.Id, null, "viewer", DateTimeOffset.UtcNow.AddDays(-100)));
            await owner.SaveChangesAsync();
        }

        (await RunPassAsync()).Should().Be(4);

        (await OwnerScalarAsync($"SELECT count(*) FROM audit.audit_logs WHERE action = '{AuditAction}' AND workspace_id IS NULL"))
            .Should().Be("0", "an entry with no workspace could not be read by any workspace admin");
        (await OwnerScalarAsync($"SELECT (metadata_json->>'rowsDeleted')::int FROM audit.audit_logs WHERE action = '{AuditAction}' AND workspace_id = '{_a.WorkspaceId}'"))
            .Should().Be("3");
        (await OwnerScalarAsync($"SELECT (metadata_json->>'rowsDeleted')::int FROM audit.audit_logs WHERE action = '{AuditAction}' AND workspace_id = '{other.WorkspaceId}'"))
            .Should().Be("1", "each workspace is told only about its own rows");
    }

    [Fact]
    public async Task AnApplicationLoginCannotDeleteFromTheTableDirectly()
    {
        await SeedAsync(old: 2, recent: 1);

        await using var db = _fixture.CreateAppContext(new FakeCurrentTenantContext());
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), new FakeCurrentTenantContext());
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyUserScopeAsync(_a.User.Id, default);

        var visible = await db.Database.SqlQueryRaw<long>("SELECT count(*) AS \"Value\" FROM governance.resource_access_changes").SingleAsync();
        visible.Should().Be(3, "a positive control: the caller sees its own workspace's rows, so a zero below is not an empty table");

        var deleted = await db.Database.ExecuteSqlRawAsync("DELETE FROM governance.resource_access_changes");
        deleted.Should().Be(0, "the application login has no DELETE policy on the access-change log");

        (await OwnerScalarAsync("SELECT count(*) FROM governance.resource_access_changes")).Should().Be("3");
    }
}
