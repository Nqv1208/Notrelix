using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Ops;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Exports;
using Notrelix.Integration.Tests.Workspaces.OrgTree;

namespace Notrelix.Integration.Tests.Analytics;

/// <summary>The dashboard export worker, on the file of a scheduled report: its job id is fixed per slot, so a lost job is a lost file.</summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class DashboardExportRecoveryTests(PostgresTestContainer db) : ExportWorkerRecoveryContract(db)
{
    private protected override async Task<Guid> QueueAsync(OrgStack stack)
    {
        var dashboard = Dashboard.Create(stack.AccountId, stack.WorkspaceId, "Weekly", stack.OwnerId, Host.Now);
        var job = new DashboardExportJob
        {
            Id = Guid.NewGuid(),
            WorkspaceId = stack.WorkspaceId,
            DashboardId = dashboard.Id,
            RequestedBy = stack.OwnerId,
            ScheduleId = Guid.NewGuid(),
            CreatedAt = Host.Now,
        };
        await Host.WithSystemContextAsync(seed =>
        {
            seed.Dashboards.Add(dashboard);
            new DashboardExportJobs(seed).Add(job);
            return Task.CompletedTask;
        });
        return job.Id;
    }

    private protected override void AddRunner(IServiceCollection services, bool mayRead)
    {
        services.AddScoped<IReportingDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        var members = new Mock<IWorkspaceMemberFacts>();
        members.Setup(m => m.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid user, CancellationToken _) => new WorkspaceMemberFact(user, "Owner", mayRead));
        services.AddSingleton(members.Object);
        services.AddSingleton(new Mock<Notrelix.Application.Features.WorkManagement.Public.Reports.IWorkReportFacts>().Object);
        services.AddSingleton(new Mock<Notrelix.Application.Features.Workspaces.Public.SpaceSubtree.ISpaceSubtreeFacts>().Object);
        services.AddScoped<DashboardWidgetFigures>();
        services.AddScoped<DashboardOpener>();
        services.AddScoped<DashboardExportRunner>();
    }

    private protected override Task<bool> RunNextAsync(IServiceProvider worker) =>
        worker.GetRequiredService<DashboardExportRunner>().RunNextAsync(CancellationToken.None);

    private protected override Task SweepAsync(IServiceProvider worker) =>
        worker.GetRequiredService<DashboardExportRunner>().SweepAsync(CancellationToken.None);

    private protected override async Task<ExportState> ReadAsync(Guid jobId)
    {
        var row = await Host.ReadAsync(c => c.ExportJobs.AsNoTracking().SingleAsync(j => j.Id == jobId));
        var phase = row.Status switch
        {
            DashboardExportStatus.Queued => ExportPhase.Queued,
            DashboardExportStatus.Running => ExportPhase.Running,
            DashboardExportStatus.Completed => ExportPhase.Done,
            DashboardExportStatus.Failed => ExportPhase.Failed,
            _ => throw new InvalidOperationException($"Unexpected status {row.Status}."),
        };
        return new ExportState(phase, row.StorageKey, row.ErrorMessage);
    }

    private protected override Task<int> AnnouncementsAsync(Guid jobId) =>
        Host.ReadAsync(c => c.NotificationItems.IgnoreQueryFilters().CountAsync(n => n.DeduplicationKey!.Contains(jobId.ToString("N"))));
}
