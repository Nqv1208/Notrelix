using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Common.Storage;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Domain.Analytics.Schedules;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Workspaces.OrgTree;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Analytics;

/// <summary>
/// A report schedule against PostgreSQL: a due weekly schedule queues one file per recipient and moves to the next Monday, the same slot
/// never queues a second file (the retry key), a built file ends with one Inbox notice for its recipient only, and a recipient who is no
/// longer an active member is skipped with no file and no notice while the others still get theirs. Needs Docker locally.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class ReportScheduleRunnerIntegrationTests
{
    private readonly OrgTreeTestHost _host;

    public ReportScheduleRunnerIntegrationTests(PostgresTestContainer db) => _host = new OrgTreeTestHost(db);

    private async Task<(OrgStack Stack, Guid ScheduleId, Guid DashboardId, Guid Other)> SeedAsync(DashboardVisibility visibility = DashboardVisibility.Workspace)
    {
        var stack = await _host.SeedWorkspaceAsync();
        var dashboard = Dashboard.Create(stack.AccountId, stack.WorkspaceId, "Weekly", stack.OwnerId, _host.Now);
        if (visibility == DashboardVisibility.Workspace) dashboard.ChangeVisibility(DashboardVisibility.Workspace, stack.OwnerId, _host.Now);
        var other = Guid.NewGuid();
        var schedule = ReportSchedule.Create(
            stack.AccountId, stack.WorkspaceId, dashboard.Id, stack.OwnerId, ReportCadence.Weekly, [stack.OwnerId, other], _host.Now.AddDays(-8));
        await _host.WithSystemContextAsync(seed =>
        {
            seed.Dashboards.Add(dashboard);
            seed.ReportSchedules.Add(schedule);
            return Task.CompletedTask;
        });
        return (stack, schedule.Id, dashboard.Id, other);
    }

    private ServiceProvider Provider(OrgStack stack, InMemoryStorageService storage, Guid? removedMember = null) =>
        _host.CreateProvider(stack.AccountId, stack.OwnerId, services =>
        {
            services.AddScoped<IReportingDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
            services.AddSingleton<IStorageService>(storage);
            var members = new Mock<IWorkspaceMemberFacts>();
            members.Setup(m => m.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid _, Guid user, CancellationToken _) => new WorkspaceMemberFact(user, "Member", user != removedMember));
            services.AddSingleton(members.Object);
            services.AddSingleton(new Mock<Notrelix.Application.Features.WorkManagement.Public.Reports.IWorkReportFacts>().Object);
            services.AddSingleton(new Mock<Notrelix.Application.Features.Workspaces.Public.SpaceSubtree.ISpaceSubtreeFacts>().Object);
            services.AddScoped<DashboardWidgetFigures>();
            services.AddScoped<DashboardOpener>();
            services.AddScoped<DashboardExportRunner>();
        });

    /// <summary>The files of this workspace: the database is shared, so a drain may also build another test's queued job.</summary>
    private static IReadOnlyList<string> FilesOf(InMemoryStorageService storage, OrgStack stack) =>
        storage.Files.Keys.Where(k => k.StartsWith($"{stack.AccountId:N}/{stack.WorkspaceId:N}/", StringComparison.Ordinal)).ToList();

    private static async Task<int> QueueAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<DashboardExportRunner>().QueueDueSchedulesAsync(CancellationToken.None);
    }

    private static async Task DrainAsync(ServiceProvider provider)
    {
        while (true)
        {
            using var scope = provider.CreateScope();
            if (!await scope.ServiceProvider.GetRequiredService<DashboardExportRunner>().RunNextAsync(CancellationToken.None)) return;
        }
    }

    [Fact]
    public async Task ADueScheduleQueuesOneFilePerRecipientOnce_AndMovesToTheNextMonday()
    {
        var (stack, scheduleId, dashboardId, other) = await SeedAsync();
        using var provider = Provider(stack, new InMemoryStorageService());
        var slot = (await _host.ReadAsync(c => c.ReportSchedules.AsNoTracking().SingleAsync(s => s.Id == scheduleId))).NextRunAt;

        (await QueueAsync(provider)).Should().Be(2);
        (await QueueAsync(provider)).Should().Be(0, "the slot was taken");

        var jobs = await _host.ReadAsync(c => c.ExportJobs.AsNoTracking().Where(j => j.SourceResourceId == dashboardId).ToListAsync());
        jobs.Select(j => j.RequestedByUserId).Should().BeEquivalentTo(new Guid?[] { stack.OwnerId, other });
        jobs.Should().OnlyContain(j => j.Status == "queued" && j.JobType == "dashboard-csv");
        var schedule = await _host.ReadAsync(c => c.ReportSchedules.AsNoTracking().SingleAsync(s => s.Id == scheduleId));
        schedule.NextRunAt.DayOfWeek.Should().Be(DayOfWeek.Monday);
        schedule.NextRunAt.Should().BeAfter(_host.Now);
        schedule.LastRunAt.Should().Be(_host.Now);

        // The same slot asked for again (a crash after the queue, a manual reset) cannot queue a second file for anyone.
        await _host.WithSystemContextAsync(async c =>
        {
            var row = await c.ReportSchedules.SingleAsync(s => s.Id == scheduleId);
            c.Entry(row).Property(nameof(ReportSchedule.NextRunAt)).CurrentValue = slot;
            await c.SaveChangesAsync();
        });
        (await QueueAsync(provider)).Should().Be(0, "the files of this slot exist, so nothing is queued twice");
        (await _host.ReadAsync(c => c.ExportJobs.AsNoTracking().CountAsync(j => j.SourceResourceId == dashboardId))).Should().Be(2);
    }

    [Fact]
    public async Task ABuiltFileEndsWithOneInboxNoticeForItsRecipient()
    {
        var (stack, _, dashboardId, other) = await SeedAsync();
        var storage = new InMemoryStorageService();
        using var provider = Provider(stack, storage);

        await QueueAsync(provider);
        await DrainAsync(provider);

        FilesOf(storage, stack).Should().HaveCount(2);
        var notices = await _host.ReadAsync(c => c.NotificationItems.AsNoTracking().Where(n => n.ResourceId == dashboardId).ToListAsync());
        notices.Should().HaveCount(2);
        notices.Should().OnlyContain(n => n.ActionUrl == $"/workspaces/{stack.WorkspaceId}/reports?report={dashboardId}");
        var recipients = await _host.ReadAsync(c => c.NotificationRecipients.AsNoTracking().Where(r => notices.Select(n => n.Id).Contains(r.NotificationId)).ToListAsync());
        recipients.Select(r => r.RecipientUserId).Should().BeEquivalentTo(new[] { stack.OwnerId, other });
    }

    [Fact]
    public async Task ARecipientWhoLeftTheWorkspaceIsSkipped_WithNoFileAndNoNotice_WhileTheOthersStillGetTheirs()
    {
        var (stack, _, dashboardId, other) = await SeedAsync();
        var storage = new InMemoryStorageService();
        using var provider = Provider(stack, storage, removedMember: other);

        await QueueAsync(provider);
        await DrainAsync(provider);

        FilesOf(storage, stack).Should().ContainSingle();
        var jobs = await _host.ReadAsync(c => c.ExportJobs.AsNoTracking().Where(j => j.SourceResourceId == dashboardId).ToListAsync());
        jobs.Single(j => j.RequestedByUserId == other).Status.Should().Be("failed");
        jobs.Single(j => j.RequestedByUserId == other).ErrorMessage.Should().Be("no-access");
        jobs.Single(j => j.RequestedByUserId == stack.OwnerId).Status.Should().Be("completed");
        var recipients = await _host.ReadAsync(c => c.NotificationRecipients.AsNoTracking().Where(r => r.RecipientUserId == other).ToListAsync());
        recipients.Should().BeEmpty();
    }

    [Fact]
    public async Task ADashboardThatBecamePrivateOpensForItsOwnerOnly_SoTheOtherRecipientIsSkippedAtSendTime()
    {
        var (stack, _, dashboardId, other) = await SeedAsync(DashboardVisibility.Private);
        var storage = new InMemoryStorageService();
        using var provider = Provider(stack, storage);

        await QueueAsync(provider);
        await DrainAsync(provider);

        FilesOf(storage, stack).Should().ContainSingle();
        (await _host.ReadAsync(c => c.ExportJobs.AsNoTracking().SingleAsync(j => j.SourceResourceId == dashboardId && j.RequestedByUserId == other)))
            .Status.Should().Be("failed");
    }
}
