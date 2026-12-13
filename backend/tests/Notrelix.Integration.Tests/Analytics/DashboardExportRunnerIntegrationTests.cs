using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Common.Storage;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Analytics.Dashboards.Queries.GetDashboard;
using Notrelix.Application.Features.Analytics.Dashboards.Services;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Analytics.Dashboards;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Ops;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Workspaces.OrgTree;

namespace Notrelix.Integration.Tests.Analytics;

/// <summary>
/// The dashboard export worker against PostgreSQL: its raw claim takes only its own queued jobs, a queued job for a dashboard the
/// requester may open ends completed with the file in storage and an expiry 24 hours out, a requester who is no longer an active member
/// ends failed with no file, and the sweep deletes the file of an expired job. Needs Docker locally.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class DashboardExportRunnerIntegrationTests
{
    private readonly OrgTreeTestHost _host;

    public DashboardExportRunnerIntegrationTests(PostgresTestContainer db) => _host = new OrgTreeTestHost(db);

    private sealed class MemoryStorage : IStorageService
    {
        public ConcurrentDictionary<string, byte[]> Files { get; } = new();

        public async Task WriteAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
        {
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, cancellationToken);
            Files[key] = copy.ToArray();
        }

        public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(Files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);

        public async IAsyncEnumerable<StorageObjectInfo> ListAsync(string prefix, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var key in Files.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)))
                yield return new StorageObjectInfo(key, DateTimeOffset.UtcNow);
            await Task.CompletedTask;
        }

        public Task DeleteAsync(string key, CancellationToken cancellationToken)
        {
            Files.TryRemove(key, out _);
            return Task.CompletedTask;
        }
    }

    private async Task<(OrgStack Stack, DashboardExportJob Job)> QueueAsync(bool dashboardExists = true)
    {
        var stack = await _host.SeedWorkspaceAsync();
        var dashboard = Dashboard.Create(stack.AccountId, stack.WorkspaceId, "Weekly", stack.OwnerId, _host.Now);
        var job = new DashboardExportJob
        {
            Id = Guid.NewGuid(),
            WorkspaceId = stack.WorkspaceId,
            DashboardId = dashboardExists ? dashboard.Id : Guid.NewGuid(),
            RequestedBy = stack.OwnerId,
            CreatedAt = _host.Now,
        };
        await _host.WithSystemContextAsync(seed =>
        {
            seed.Dashboards.Add(dashboard);
            new DashboardExportJobs(seed).Add(job);
            return Task.CompletedTask;
        });
        return (stack, job);
    }

    private ServiceProvider Provider(OrgStack stack, MemoryStorage storage, bool activeRequester) =>
        _host.CreateProvider(stack.AccountId, stack.OwnerId, services =>
        {
            services.AddScoped<IReportingDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
            services.AddSingleton<IStorageService>(storage);
            var members = new Mock<IWorkspaceMemberFacts>();
            members.Setup(m => m.FindAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid _, Guid user, CancellationToken _) => new WorkspaceMemberFact(user, "Owner", activeRequester));
            services.AddSingleton(members.Object);
            services.AddSingleton(new Mock<Notrelix.Application.Features.WorkManagement.Public.Reports.IWorkReportFacts>().Object);
            services.AddSingleton(new Mock<Notrelix.Application.Features.Workspaces.Public.SpaceSubtree.ISpaceSubtreeFacts>().Object);
            services.AddScoped<DashboardWidgetFigures>();
            services.AddScoped<DashboardOpener>();
            services.AddScoped<DashboardExportRunner>();
        });

    [Fact]
    public async Task AQueuedJobIsBuiltIntoAFileThatExpiresAfterADay_AndNothingIsLeftToClaim()
    {
        var (stack, job) = await QueueAsync();
        var storage = new MemoryStorage();
        using var provider = Provider(stack, storage, activeRequester: true);

        using (var scope = provider.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<DashboardExportRunner>().RunNextAsync(CancellationToken.None));
        using (var scope = provider.CreateScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<DashboardExportRunner>().RunNextAsync(CancellationToken.None));

        var row = await _host.ReadAsync(c => c.ExportJobs.AsNoTracking().SingleAsync(j => j.Id == job.Id));
        var done = DashboardExportJobs.From(row);
        Assert.Equal(DashboardExportStatus.Completed, done.Status);
        Assert.Equal("Weekly.csv", done.FileName);
        Assert.Equal(_host.Now.AddHours(24), done.ExpiresAt);
        var file = Assert.Single(storage.Files);
        Assert.Equal(row.StorageKey, file.Key);
        Assert.StartsWith("widget,metric", Encoding.UTF8.GetString(file.Value).TrimStart('﻿'));
        Assert.Equal(file.Value.Length, done.SizeBytes);
    }

    [Fact]
    public async Task ARequesterWhoIsNoLongerAnActiveMemberGetsNoFile()
    {
        var (stack, job) = await QueueAsync();
        var storage = new MemoryStorage();
        using var provider = Provider(stack, storage, activeRequester: false);

        using (var scope = provider.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<DashboardExportRunner>().RunNextAsync(CancellationToken.None));

        var done = DashboardExportJobs.From(await _host.ReadAsync(c => c.ExportJobs.AsNoTracking().SingleAsync(j => j.Id == job.Id)));
        Assert.Equal(DashboardExportStatus.Failed, done.Status);
        Assert.Equal("no-access", done.FailureCode);
        Assert.Empty(storage.Files);
    }

    [Fact]
    public async Task ADashboardTheRequesterCannotOpenFailsTheJobWithNoFile()
    {
        var (stack, job) = await QueueAsync(dashboardExists: false);
        var storage = new MemoryStorage();
        using var provider = Provider(stack, storage, activeRequester: true);

        using (var scope = provider.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<DashboardExportRunner>().RunNextAsync(CancellationToken.None));

        var done = DashboardExportJobs.From(await _host.ReadAsync(c => c.ExportJobs.AsNoTracking().SingleAsync(j => j.Id == job.Id)));
        Assert.Equal(DashboardExportStatus.Failed, done.Status);
        Assert.Empty(storage.Files);
    }

    [Fact]
    public async Task TheSweepDeletesTheFileOfAnExpiredJob()
    {
        var (stack, job) = await QueueAsync();
        var storage = new MemoryStorage();
        using var provider = Provider(stack, storage, activeRequester: true);
        using (var scope = provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<DashboardExportRunner>().RunNextAsync(CancellationToken.None);
        Assert.Single(storage.Files);

        _host.Now = _host.Now.AddHours(25);
        using (var scope = provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<DashboardExportRunner>().SweepAsync(CancellationToken.None);

        var row = await _host.ReadAsync(c => c.ExportJobs.AsNoTracking().SingleAsync(j => j.Id == job.Id));
        Assert.Equal(DashboardExportStatus.Expired, row.Status);
        Assert.Null(row.StorageKey);
        Assert.Empty(storage.Files);
    }
}
