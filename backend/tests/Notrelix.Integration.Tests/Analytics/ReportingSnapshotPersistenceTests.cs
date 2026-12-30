using Npgsql;
using Notrelix.Domain.Analytics.Snapshots;
using Notrelix.Domain.SharedKernel;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Analytics;

[Collection("Database")]
public class ReportingSnapshotPersistenceTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public ReportingSnapshotPersistenceTests(PostgresTestContainer db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static ReportSnapshotLineage Lineage(Guid subject, DateTimeOffset cutoff, int version = 1) =>
        ReportSnapshotLineage.Create(subject, "items-by-status", version, cutoff);

    [Fact]
    public async Task Capture_RoundTrips_PayloadAndCutoffIdentically()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var ctx = _db.CreateOwnerContext(tenant);

        var subject = Guid.NewGuid();
        var cutoff = new DateTimeOffset(2026, 12, 13, 6, 0, 0, TimeSpan.Zero);
        var payload = ReportSnapshotPayload.CreateV1("dashboard-widget", JsonValue.Create("""{"total":42}"""));
        var snapshot = ReportingSnapshot.Capture(Guid.NewGuid(), Guid.NewGuid(), payload, Lineage(subject, cutoff, 3), cutoff.AddMinutes(2));
        ctx.ReportingSnapshots.Add(snapshot);
        await ctx.SaveChangesAsync();

        await using var fresh = _db.CreateOwnerContext(tenant);
        var loaded = await fresh.ReportingSnapshots.IgnoreQueryFilters().FirstAsync(s => s.Id == snapshot.Id);

        loaded.Payload.Should().Be(payload);
        loaded.SourceCutoff.Should().Be(cutoff);
        loaded.SubjectId.Should().Be(subject);
        loaded.MetricId.Should().Be("items-by-status");
        loaded.MetricVersion.Should().Be(3);
    }

    [Fact]
    public async Task SameSubjectMetricVersionAndCutoff_IsStoredOnce_ButAnotherCutoffOrVersionIsNot()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        var accountId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var subject = Guid.NewGuid();
        // Both cutoffs used below (cutoff and cutoff + 1 h) must lie before the capture time.
        var cutoff = DateTimeOffset.UtcNow.AddHours(-2);
        var payload = ReportSnapshotPayload.CreateV1("dashboard-widget", JsonValue.Create("""{"total":1}"""));

        ReportingSnapshot Make(DateTimeOffset at, int version = 1) =>
            ReportingSnapshot.Capture(accountId, workspaceId, payload, Lineage(subject, at, version), DateTimeOffset.UtcNow);

        await using (var first = _db.CreateOwnerContext(tenant))
        {
            first.ReportingSnapshots.Add(Make(cutoff));
            await first.SaveChangesAsync();
        }

        await using (var other = _db.CreateOwnerContext(tenant))
        {
            other.ReportingSnapshots.AddRange(Make(cutoff.AddHours(1)), Make(cutoff, 2));
            await other.SaveChangesAsync();
        }

        await using var duplicate = _db.CreateOwnerContext(tenant);
        duplicate.ReportingSnapshots.Add(Make(cutoff));
        var act = () => duplicate.SaveChangesAsync();
        await act.Should().ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>();
    }

    [Fact]
    public async Task SchemaV2Snapshot_RoundTrips_RetainsVersion()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var ctx = _db.CreateOwnerContext(tenant);

        var accountId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var payload = ReportSnapshotPayload.Create("BoardSummary", 2, JsonValue.Create("""{"total":42}"""));
        var snapshot = ReportingSnapshot.Capture(accountId, workspaceId, payload, Lineage(Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1)), DateTimeOffset.UtcNow);

        ctx.ReportingSnapshots.Add(snapshot);
        await ctx.SaveChangesAsync();

        await using var fresh = _db.CreateOwnerContext(tenant);
        var loaded = await fresh.ReportingSnapshots
            .IgnoreQueryFilters()
            .FirstAsync(s => s.Id == snapshot.Id);

        loaded.SchemaVersion.Should().Be(2);
        loaded.ReportType.Should().Be("BoardSummary");
        loaded.Payload.Should().Be(payload);
    }

    [Fact]
    public async Task SchemaV1Snapshot_RoundTrips_AsVersion1()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var ctx = _db.CreateOwnerContext(tenant);

        var payload = ReportSnapshotPayload.CreateV1("BoardVelocity", JsonValue.Create("""{"total":100}"""));
        var snapshot = ReportingSnapshot.Capture(Guid.NewGuid(), Guid.NewGuid(), payload, Lineage(Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1)), DateTimeOffset.UtcNow);

        ctx.ReportingSnapshots.Add(snapshot);
        await ctx.SaveChangesAsync();

        await using var fresh = _db.CreateOwnerContext(tenant);
        var loaded = await fresh.ReportingSnapshots
            .IgnoreQueryFilters()
            .FirstAsync(s => s.Id == snapshot.Id);

        loaded.SchemaVersion.Should().Be(1);
        loaded.Payload.Should().Be(payload);
    }

    [Fact]
    public async Task LegacyRowWithoutSchemaVersion_LoadsAsVersion1()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var ctx = _db.CreateOwnerContext(tenant);

        var accountId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var data = """{"total":7}""";
        var capturedAt = DateTimeOffset.UtcNow;

        await using var conn = new NpgsqlConnection(_db.OwnerConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO reporting.reporting_snapshots (id, account_id, workspace_id, report_type, data, captured_at)
            VALUES (@id, @accountId, @workspaceId, @reportType, @data::jsonb, @capturedAt)
            """;
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("accountId", accountId);
        cmd.Parameters.AddWithValue("workspaceId", workspaceId);
        cmd.Parameters.AddWithValue("reportType", "BoardSummary");
        cmd.Parameters.AddWithValue("data", data);
        cmd.Parameters.AddWithValue("capturedAt", capturedAt);
        await cmd.ExecuteNonQueryAsync();

        await using var fresh = _db.CreateOwnerContext(tenant);
        var loaded = await fresh.ReportingSnapshots
            .IgnoreQueryFilters()
            .FirstAsync(s => s.WorkspaceId == workspaceId);

        loaded.SchemaVersion.Should().Be(1);
        var expected = ReportSnapshotPayload.CreateV1("BoardSummary", JsonValue.Create(data));
        loaded.Payload.Should().Be(expected);
    }
}
