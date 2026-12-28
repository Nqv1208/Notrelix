using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Features.Chat.Abstractions;
using Notrelix.Application.Features.Chat.Audit.Services;
using Notrelix.Application.Features.Chat.Exports;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Chat.Exports;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Exports;
using Notrelix.Integration.Tests.Workspaces.OrgTree;

namespace Notrelix.Integration.Tests.Chat;

/// <summary>The chat data export worker (UC-CHT-H06).</summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class ChatExportRecoveryTests(PostgresTestContainer db) : ExportWorkerRecoveryContract(db)
{
    private protected override async Task<Guid> QueueAsync(OrgStack stack)
    {
        var job = ChatExportJob.Request(stack.AccountId, stack.WorkspaceId, stack.OwnerId, stack.OwnerId, null, null, Host.Now);
        await Host.WithSystemContextAsync(seed =>
        {
            seed.ChatExportJobs.Add(job);
            return Task.CompletedTask;
        });
        return job.Id;
    }

    private protected override void AddRunner(IServiceCollection services, bool mayRead)
    {
        services.AddScoped<IChatDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        var members = new Mock<IWorkspaceMemberFacts>();
        members.Setup(m => m.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid user, CancellationToken _) => new WorkspaceMemberFact(user, "Owner", mayRead));
        services.AddSingleton(members.Object);
        services.AddScoped<IChatSystemAudit, ChatSystemAudit>();
        services.AddScoped<ChatExportBuilder>();
        services.AddScoped<ChatExportRunner>();
    }

    private protected override Task<bool> RunNextAsync(IServiceProvider worker) =>
        worker.GetRequiredService<ChatExportRunner>().RunNextAsync(CancellationToken.None);

    private protected override Task SweepAsync(IServiceProvider worker) =>
        worker.GetRequiredService<ChatExportRunner>().SweepAsync(CancellationToken.None);

    private protected override async Task<ExportState> ReadAsync(Guid jobId)
    {
        var job = await Host.ReadAsync(c => c.ChatExportJobs.AsNoTracking().SingleAsync(j => j.Id == jobId));
        var phase = job.Status switch
        {
            ChatExportStatus.Queued => ExportPhase.Queued,
            ChatExportStatus.Running => ExportPhase.Running,
            ChatExportStatus.Ready => ExportPhase.Done,
            ChatExportStatus.Failed => ExportPhase.Failed,
            _ => throw new InvalidOperationException($"Unexpected status {job.Status}."),
        };
        return new ExportState(phase, job.StorageKey, job.FailureCode);
    }

    private protected override Task<int> AnnouncementsAsync(Guid jobId) =>
        Host.ReadAsync(c => c.EnterpriseAuditLogs.IgnoreQueryFilters().CountAsync(a => a.Action == ChatSystemAudit.ExportCompleted && a.ResourceId == jobId));
}
