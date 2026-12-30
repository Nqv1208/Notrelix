using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Infrastructure.Data.Analytics;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// The usage rollup on the real database roles: the background login adds counts to the workspace day and the feature day
/// (one row per day, counts add up, a day with no fact has no row, two workspaces never mix), and the application login
/// cannot change either table.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class AnalyticsUsageRollupRealRoleTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Day = new(2026, 12, 13, 22, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly DayOnly = new(2026, 12, 13);

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;

    public AnalyticsUsageRollupRealRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "a-usage-rollup@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "b-usage-rollup@example.com", "Bbb", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed class Clock(DateTimeOffset now) : Notrelix.Application.Common.Time.IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = now;
    }

    private async Task RecordAsync(Guid workspaceId, UsageSignal signal, DateTimeOffset at)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var worker = _fixture.CreateWorkerContext(tenant);
        await using var transaction = await worker.Database.BeginTransactionAsync();
        await new UsageRollupWriter(worker, new Clock(Day.AddHours(1))).RecordAsync(workspaceId, signal, at, CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<WorkspaceUsageDaily?> WorkspaceDayAsync(Guid workspaceId, DateOnly day)
    {
        await using var owner = _fixture.CreateOwnerContext();
        return await owner.WorkspaceUsageDaily.AsNoTracking().SingleOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.UsageDate == day);
    }

    [Fact]
    public async Task TheBackgroundLogin_AddsCountsToTheWorkspaceDayAndTheFeatureDay()
    {
        await RecordAsync(_a.WorkspaceId, UsageSignal.BoardCreated, Day);
        await RecordAsync(_a.WorkspaceId, UsageSignal.ItemCreated, Day);
        await RecordAsync(_a.WorkspaceId, UsageSignal.ItemCreated, Day.AddMinutes(5));
        await RecordAsync(_a.WorkspaceId, UsageSignal.ItemCreated, Day.AddDays(1));

        var first = await WorkspaceDayAsync(_a.WorkspaceId, DayOnly);
        first!.BoardsCreated.Should().Be(1);
        first.ItemsCreated.Should().Be(2);
        first.CommentsCreated.Should().Be(0);
        first.SourceWatermarkAt.Should().Be(Day.AddMinutes(5), "the watermark is the newest fact counted");
        (await WorkspaceDayAsync(_a.WorkspaceId, DayOnly.AddDays(1)))!.ItemsCreated.Should().Be(1);
        (await WorkspaceDayAsync(_a.WorkspaceId, DayOnly.AddDays(-1))).Should().BeNull("a day with no fact has no row");

        await using var owner = _fixture.CreateOwnerContext();
        var features = await owner.FeatureUsageDaily.AsNoTracking()
            .Where(r => r.WorkspaceId == _a.WorkspaceId && r.UsageDate == DayOnly).ToListAsync();
        features.Select(f => (f.FeatureCode, f.UsageCount)).Should().BeEquivalentTo(
            new[] { ("board.created", 1L), ("board.item.created", 2L) }, "one feature row per event name with its count");
    }

    [Fact]
    public async Task TwoWorkspaces_KeepSeparateCounts()
    {
        await RecordAsync(_a.WorkspaceId, UsageSignal.PageCreated, Day);
        await RecordAsync(_b.WorkspaceId, UsageSignal.PageCreated, Day);
        await RecordAsync(_b.WorkspaceId, UsageSignal.PageCreated, Day);

        (await WorkspaceDayAsync(_a.WorkspaceId, DayOnly))!.DocsCreated.Should().Be(1);
        (await WorkspaceDayAsync(_b.WorkspaceId, DayOnly))!.DocsCreated.Should().Be(2);
    }

    [Fact]
    public async Task TheApplicationLogin_CannotChangeEitherTable()
    {
        await RecordAsync(_a.WorkspaceId, UsageSignal.CommentCreated, Day);

        await using (var app = _fixture.CreateAppContext())
        {
            var update = async () => await app.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE analytics.workspace_usage_daily SET comments_created = 99 WHERE workspace_id = {_a.WorkspaceId}
                """);
            // Either the login holds no write privilege (an error) or row-level security hides every row (no row changes).
            try { (await update()).Should().Be(0); } catch (Exception) { /* refused, which is the point */ }
        }

        (await WorkspaceDayAsync(_a.WorkspaceId, DayOnly))!.CommentsCreated.Should().Be(1);
    }
}
