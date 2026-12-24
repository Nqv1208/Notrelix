using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Application.Features.WorkManagement.Ordering;
using Notrelix.Application.Features.WorkManagement.Transfer;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data.Ops;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Exports;
using Notrelix.Integration.Tests.Workspaces.OrgTree;

namespace Notrelix.Integration.Tests.WorkManagement;

/// <summary>The board export worker (UC-WM-B31).</summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class BoardExportRecoveryTests(PostgresTestContainer db) : ExportWorkerRecoveryContract(db)
{
    private protected override async Task<Guid> QueueAsync(OrgStack stack)
    {
        var job = new TransferJob
        {
            Kind = TransferKind.Export,
            Id = Guid.NewGuid(),
            WorkspaceId = stack.WorkspaceId,
            BoardId = await Host.SeedBoardAsync(stack, "Roadmap"),
            UserId = stack.OwnerId,
            Status = TransferStatus.Queued,
            Format = TabularWriter.Csv,
            OptionsJson = TransferJson.Write(new ExportOptions(stack.AccountId, "Roadmap.csv", BoardExportBuilder.ScopeAll, null, null, "en")),
            CreatedAt = Host.Now,
        };
        await Host.WithSystemContextAsync(seed =>
        {
            new BoardTransferJobs(seed).Add(job);
            return Task.CompletedTask;
        });
        return job.Id;
    }

    private protected override void AddRunner(IServiceCollection services, bool mayRead)
    {
        if (!mayRead)
        {
            var nothing = new Mock<IResourceVisibility>();
            nothing.Setup(v => v.VisibleBoardIdsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
            nothing.Setup(v => v.VisibleArchivedBoardIdsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
            services.AddSingleton(nothing.Object);
        }

        services.AddScoped<IBoardTransferJobs, BoardTransferJobs>();
        services.AddSingleton<ITransferProgress, TransferProgress>();
        services.AddSingleton(new Mock<IBoardItemKeyAllocator>().Object);
        services.AddSingleton(new Mock<IWorkOrderingScopeLock>().Object);
        services.AddScoped<BoardExportBuilder>();
        services.AddScoped<ImportPeopleDirectory>();
        services.AddScoped<BoardTransferRunner>();
    }

    private protected override Task<bool> RunNextAsync(IServiceProvider worker) =>
        worker.GetRequiredService<BoardTransferRunner>().RunNextAsync(CancellationToken.None);

    private protected override Task SweepAsync(IServiceProvider worker) =>
        worker.GetRequiredService<BoardTransferRunner>().SweepAsync(CancellationToken.None);

    private protected override async Task<ExportState> ReadAsync(Guid jobId)
    {
        var job = (await Host.ReadAsync(c => new BoardTransferJobs(c).FindAsync(TransferKind.Export, jobId, CancellationToken.None)))!;
        var phase = job.Status switch
        {
            TransferStatus.Queued => ExportPhase.Queued,
            TransferStatus.Running => ExportPhase.Running,
            TransferStatus.Ready => ExportPhase.Done,
            TransferStatus.Failed => ExportPhase.Failed,
            _ => throw new InvalidOperationException($"Unexpected status {job.Status}."),
        };
        return new ExportState(phase, job.StorageKey, job.Detail<ExportOutcome>()?.FailureCode);
    }

    private protected override Task<int> AnnouncementsAsync(Guid jobId) =>
        Host.ReadAsync(c => c.NotificationItems.IgnoreQueryFilters().CountAsync(n => n.DeduplicationKey!.Contains(jobId.ToString("N"))));
}
