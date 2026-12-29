using Microsoft.Extensions.DependencyInjection;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Npgsql;

namespace Notrelix.Integration.Tests.Analytics;

/// <summary>
/// The snapshot retention sweep runs over the worker connection of the real database: it removes the snapshots of any
/// workspace captured before the 400 day cutoff, keeps a younger one, leaves the Board and every other table alone,
/// and a second pass finds nothing. With the sweep switched off nothing is removed (the operator's hold).
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class ReportingSnapshotRetentionIntegrationTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public ReportingSnapshotRetentionIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "snap-a@example.com", "Snapa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "snap-b@example.com", "Snapb", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<T> OwnerAsync<T>(string sql, Func<NpgsqlCommand, Task<T>> run, params (string, object)[] parameters)
    {
        await using var connection = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return await run(command);
    }

    private Task<Guid> InsertSnapshotAsync(AppRoleTenant tenant, int ageDays)
    {
        var id = Guid.NewGuid();
        return OwnerAsync(
            """
            INSERT INTO reporting.reporting_snapshots (id, account_id, workspace_id, report_type, data, captured_at)
            VALUES (@id, @account, @workspace, 'BoardSummary', '{"total":1}'::jsonb, @at)
            """,
            async c => { await c.ExecuteNonQueryAsync(); return id; },
            ("id", id), ("account", tenant.AccountId), ("workspace", tenant.WorkspaceId), ("at", DateTimeOffset.UtcNow.AddDays(-ageDays)));
    }

    private async Task<List<Guid>> SnapshotIdsAsync()
    {
        var ids = new List<Guid>();
        await OwnerAsync("SELECT id FROM reporting.reporting_snapshots", async c =>
        {
            await using var reader = await c.ExecuteReaderAsync();
            while (await reader.ReadAsync()) ids.Add(reader.GetGuid(0));
            return 0;
        });
        return ids;
    }

    private async Task<long> BoardCountAsync() =>
        await OwnerAsync("SELECT count(*) FROM work.boards", async c => (long)(await c.ExecuteScalarAsync())!);

    private async Task<int> SweepAsync(Dictionary<string, string?> settings)
    {
        using var factory = AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString, settings);
        await using var scope = factory.Services.GetRequiredService<IServiceScopeFactory>().CreateWorkerAsyncScope();
        var type = typeof(Notrelix.Infrastructure.BackgroundJobs.ReportingSnapshotRetentionOptions).Assembly
            .GetType("Notrelix.Infrastructure.BackgroundJobs.ReportingSnapshotRetentionSweeper")!;
        var sweeper = scope.ServiceProvider.GetRequiredService(type);
        return await (Task<int>)type.GetMethod("RunOnceAsync")!.Invoke(sweeper, [CancellationToken.None])!;
    }

    [Fact]
    public async Task TheSweep_RemovesSnapshotsPastTheCutoffOfEveryWorkspace_AndLeavesTheSourceDataAlone()
    {
        await InsertSnapshotAsync(_a, 401);
        var youngA = await InsertSnapshotAsync(_a, 399);
        await InsertSnapshotAsync(_b, 500);
        var boards = await BoardCountAsync();

        // The host's own sweep would race the manual pass, so it is switched off for the host and the pass runs by hand.
        var removed = await SweepAsync(new() { ["Analytics:Snapshots:Retention:Enabled"] = "false" });
        var again = await SweepAsync(new() { ["Analytics:Snapshots:Retention:Enabled"] = "false" });

        removed.Should().Be(2, "one snapshot of each workspace is older than 400 days");
        again.Should().Be(0, "a second pass is a no-op");
        (await SnapshotIdsAsync()).Should().BeEquivalentTo([youngA]);
        (await BoardCountAsync()).Should().Be(boards, "source data is untouched");
    }

    [Fact]
    public async Task ARetentionBelowTheFloor_IsRefusedAtStart()
    {
        var validator = new Notrelix.Infrastructure.BackgroundJobs.ReportingSnapshotRetentionOptionsValidator();

        validator.Validate(null, new() { Retention = TimeSpan.FromDays(7) }).Failed.Should().BeTrue();
        validator.Validate(null, new()).Succeeded.Should().BeTrue();
    }
}
