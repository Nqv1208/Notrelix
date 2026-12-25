using System.Text;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Common.Storage;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Application.Features.WorkManagement.Ordering;
using Notrelix.Application.Features.WorkManagement.Transfer;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Data.Ops;
using Notrelix.Infrastructure.Data.WorkManagement;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Exports;
using Notrelix.Integration.Tests.Workspaces.OrgTree;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.WorkManagement;

/// <summary>
/// The board import worker (UC-WM-B29) against PostgreSQL when it is slow, dies or gets a wrong answer from the database. An import whose
/// items exist always says so, because a person who reads "failed" imports the file again and gets every item twice.
/// The database is shared, so a worker may also take another test's queued job: every check is on this test's own jobs. Needs Docker locally.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class BoardImportRecoveryTests(PostgresTestContainer db)
{
    private const int Rows = 3;
    private static readonly TimeSpan PastTheStaleLimit = TimeSpan.FromMinutes(40);

    private readonly OrgTreeTestHost _host = new(db);
    private readonly InMemoryStorageService _storage = new();

    [Fact]
    public async Task AnImportThatFinishesWhileTheSweepRuns_StaysSucceeded_AndItsSourceFileGoesADayAfterTheUpload()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var import = await QueueAsync(stack);
        var reading = HoldAtItsFile(import);
        using var worker = Worker(stack);
        using var sweeper = Worker(stack);
        var importing = DrainAsync(worker);
        try
        {
            await reading.Reached;
            _host.Now += PastTheStaleLimit;
            // The sweep has read the job as running and is about to close it: the import ends right then.
            _storage.Deleting = async key =>
            {
                if (key != import.SourceKey) return;
                reading.Release();
                await importing.WaitAsync(Hold.Patience);
            };
            await SweepAsync(sweeper);
        }
        finally
        {
            reading.Release();
        }

        await importing.WaitAsync(Hold.Patience);
        await ShouldHaveSucceededAsync(import);
        _storage.Files.Should().ContainKey(import.SourceKey);

        _storage.Deleting = null;
        _host.Now += TimeSpan.FromDays(1);
        await SweepAsync(sweeper);

        _storage.Files.Should().NotContainKey(import.SourceKey);
        await ShouldHaveSucceededAsync(import);
    }

    [Fact]
    public async Task TheSweepClosesTheImportOfADeadWorker_AndLeavesTheOneStillAtWorkAlone()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var dead = await QueueAsync(stack);
        await DieAtItsFileAsync(stack, dead);
        var alive = await QueueAsync(stack);
        var reading = HoldAtItsFile(alive);
        using var worker = Worker(stack);
        using var sweeper = Worker(stack);
        var importing = DrainAsync(worker);
        try
        {
            await reading.Reached;
            _host.Now += PastTheStaleLimit;
            await SweepAsync(sweeper);

            var closed = await ReadAsync(dead);
            closed.Status.Should().Be(TransferStatus.Failed);
            closed.Detail<ImportOutcome>()!.FailureCode.Should().Be("error");
            (await ItemsAsync(dead)).Should().Be(0);
            _storage.Files.Should().NotContainKey(dead.SourceKey);

            (await ReadAsync(alive)).Status.Should().Be(TransferStatus.Running, "its worker is still at work");
            _storage.Files.Should().ContainKey(alive.SourceKey, "its worker has yet to read it");
        }
        finally
        {
            reading.Release();
        }

        await importing.WaitAsync(Hold.Patience);
        await ShouldHaveSucceededAsync(alive);
    }

    [Fact]
    public async Task AnImportWhoseCommitHappenedButReportedAnError_StaysSucceeded()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var import = await QueueAsync(stack);
        await RunWithCommitFaultAsync(stack, import, happens: true);

        await ShouldHaveSucceededAsync(import);
    }

    [Fact]
    public async Task AnImportWhoseCommitDidNotHappen_IsFailed_AndCountsNothingAsCreated()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var import = await QueueAsync(stack);
        await RunWithCommitFaultAsync(stack, import, happens: false);

        var job = await ReadAsync(import);
        job.Status.Should().Be(TransferStatus.Failed);
        job.Detail<ImportOutcome>()!.FailureCode.Should().Be("error");
        (await ItemsAsync(import)).Should().Be(0);
        job.Succeeded.Should().Be(0);
    }

    private sealed record Import(Guid JobId, Guid BoardId, string SourceKey);

    /// <summary>Queues the import of a small file into a new board, as the confirm step leaves it.</summary>
    private async Task<Import> QueueAsync(OrgStack stack)
    {
        var boardId = await _host.SeedBoardAsync(stack, "Roadmap");
        var jobId = Guid.NewGuid();
        var key = $"{stack.AccountId:N}/{stack.WorkspaceId:N}/transfers/{jobId:N}";
        await _storage.WriteAsync(key, new MemoryStream(Encoding.UTF8.GetBytes("Title\nPlan\nBuild\nShip\n")), "text/csv", CancellationToken.None);
        await _host.WithSystemContextAsync(seed =>
        {
            seed.BoardGroups.Add(BoardGroup.Create(
                stack.AccountId, stack.WorkspaceId, boardId, "Todo", Color.Create("#0079BF"), FractionalIndex.Create("a0"), stack.OwnerId, _host.Now));
            new BoardTransferJobs(seed).Add(new TransferJob
            {
                Kind = TransferKind.Import,
                Id = jobId,
                WorkspaceId = stack.WorkspaceId,
                BoardId = boardId,
                UserId = stack.OwnerId,
                Status = TransferStatus.Queued,
                Total = Rows,
                OptionsJson = TransferJson.Write(new ImportOptions(
                    stack.AccountId, "Roadmap.csv", TabularWriter.Csv, 22, key, Rows, ["Title"], [new ColumnMap(0, ImportPlanner.Title)])),
                CreatedAt = _host.Now,
            });
            return Task.CompletedTask;
        });
        return new Import(jobId, boardId, key);
    }

    /// <summary>One worker process on the worker login (row-level security applies), with its own tenant context, over the shared storage.</summary>
    private ServiceProvider Worker(OrgStack stack, params IInterceptor[] faults) =>
        _host.CreateProvider(stack.AccountId, stack.OwnerId, services =>
        {
            services.AddSingleton<IStorageService>(_storage);
            services.AddScoped<IBoardTransferJobs, BoardTransferJobs>();
            services.AddSingleton<ITransferProgress, TransferProgress>();
            services.AddScoped<IBoardItemKeyAllocator, PostgresBoardItemKeyAllocator>();
            services.AddScoped<IWorkOrderingScopeLock, PostgresWorkOrderingScopeLock>();
            services.AddScoped<BoardExportBuilder>();
            services.AddScoped<ImportPeopleDirectory>();
            services.AddScoped<BoardTransferRunner>();
            services.AddScoped(sp => PostgresTestContainer.CreateContextFor(
                _host.Database.WorkerConnectionString, sp.GetRequiredService<ICurrentTenantContext>(), faults));
        });

    private static async Task DrainAsync(IServiceProvider worker, Action<IServiceScope>? pass = null)
    {
        while (true)
        {
            using var scope = worker.CreateScope();
            pass?.Invoke(scope);
            if (!await scope.ServiceProvider.GetRequiredService<BoardTransferRunner>().RunNextAsync(CancellationToken.None)) return;
        }
    }

    private static async Task SweepAsync(IServiceProvider worker)
    {
        using var scope = worker.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BoardTransferRunner>().SweepAsync(CancellationToken.None);
    }

    /// <summary>The worker that takes this import stops right before it reads the file.</summary>
    private Hold HoldAtItsFile(Import import)
    {
        var hold = new Hold();
        _storage.Opening = key => key == import.SourceKey ? hold.WaitAsync() : Task.CompletedTask;
        return hold;
    }

    /// <summary>The process ends partway through the import: nothing of the runner runs again, and its connection closes.</summary>
    private async Task DieAtItsFileAsync(OrgStack stack, Import import)
    {
        var never = HoldAtItsFile(import);
        using var worker = Worker(stack);
        IServiceScope? scope = null;
        _ = DrainAsync(worker, s => scope = s);
        await never.Reached;
        scope!.Dispose();

        (await ReadAsync(import)).Status.Should().Be(TransferStatus.Running);
    }

    private async Task RunWithCommitFaultAsync(OrgStack stack, Import import, bool happens)
    {
        var fault = new CommitFault(happens);
        _storage.Opening = key => { fault.Armed = key == import.SourceKey; return Task.CompletedTask; };
        using var worker = Worker(stack, fault);
        await DrainAsync(worker);
    }

    private async Task ShouldHaveSucceededAsync(Import import)
    {
        (await ItemsAsync(import)).Should().Be(Rows);
        var job = await ReadAsync(import);
        job.Status.Should().Be(TransferStatus.Succeeded, "its items were created");
        job.Detail<ImportOutcome>()!.Created.Should().Be(Rows);
    }

    private async Task<TransferJob> ReadAsync(Import import) =>
        (await _host.ReadAsync(c => new BoardTransferJobs(c).FindAsync(TransferKind.Import, import.JobId, CancellationToken.None)))!;

    private Task<int> ItemsAsync(Import import) =>
        _host.ReadAsync(c => c.BoardItems.IgnoreQueryFilters().CountAsync(i => i.BoardId == import.BoardId));
}
