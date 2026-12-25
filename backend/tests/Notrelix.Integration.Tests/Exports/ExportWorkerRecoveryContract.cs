using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Notrelix.Application.Common.Storage;
using Notrelix.Infrastructure.Data;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Workspaces.OrgTree;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Exports;

/// <summary>Where an export job stands, whatever words its own table uses.</summary>
internal enum ExportPhase { Queued, Running, Done, Failed }

internal sealed record ExportState(ExportPhase Phase, string? StorageKey, string? Failure);

/// <summary>
/// What every worker that builds a file for a person must hold against PostgreSQL when it dies, stalls or loses its connection partway:
/// the person gets the file from the next worker, one file is left in storage, a build that is still alive keeps its job however long it
/// takes, and no worker removes the file or ends the job of another. Access is checked again on every build.
/// The database is shared, so a worker may also build another test's queued job: every check is on this test's job only. Needs Docker locally.
/// </summary>
public abstract class ExportWorkerRecoveryContract
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PastTheStaleLimit = TimeSpan.FromMinutes(20);

    private readonly OrgTreeTestHost _host;
    private readonly InMemoryStorageService _storage = new();

    protected ExportWorkerRecoveryContract(PostgresTestContainer db) => _host = new OrgTreeTestHost(db);

    private protected OrgTreeTestHost Host => _host;

    /// <summary>Queues one export asked for by the owner of a new workspace.</summary>
    private protected abstract Task<Guid> QueueAsync(OrgStack stack);

    /// <summary>Registers the runner and its ports; when <paramref name="mayRead"/> is false the requester lost access.</summary>
    private protected abstract void AddRunner(IServiceCollection services, bool mayRead);

    private protected abstract Task<bool> RunNextAsync(IServiceProvider worker);

    private protected abstract Task SweepAsync(IServiceProvider worker);

    private protected abstract Task<ExportState> ReadAsync(Guid jobId);

    /// <summary>How many times the finished export was announced (an Inbox notice or an audit fact).</summary>
    private protected abstract Task<int> AnnouncementsAsync(Guid jobId);

    [Fact]
    public async Task ABuildThatDiedAfterStoringItsFile_IsBuiltAgainByTheNextWorker_AndOneFileIsLeft()
    {
        var (stack, jobId) = await StartAsync();
        await DieAfterStoringAsync(stack, jobId);

        _host.Now += PastTheStaleLimit;
        using var next = Worker(stack);
        await SweepThenDrainAsync(next);

        var state = await ReadAsync(jobId);
        state.Phase.Should().Be(ExportPhase.Done, "the person still gets the file");
        FilesOf(jobId).Should().Equal(state.StorageKey);
        (await AnnouncementsAsync(jobId)).Should().Be(1);
    }

    [Fact]
    public async Task ARetryAfterACrash_ChecksAccessAgain_AndRemovesTheFileOfTheDeadBuild()
    {
        var (stack, jobId) = await StartAsync();
        await DieAfterStoringAsync(stack, jobId);

        _host.Now += PastTheStaleLimit;
        using var next = Worker(stack, mayRead: false);
        await SweepThenDrainAsync(next);

        var state = await ReadAsync(jobId);
        state.Phase.Should().Be(ExportPhase.Failed);
        state.Failure.Should().Be("no-access");
        FilesOf(jobId).Should().BeEmpty();
    }

    [Fact]
    public async Task ABuildPastTheStaleLimitThatIsStillAlive_KeepsItsJob()
    {
        var (stack, jobId) = await StartAsync();
        var slow = new Hold();
        _storage.Stored = key => IsOf(key, jobId) ? slow.WaitAsync() : Task.CompletedTask;
        using var worker = Worker(stack);
        var building = DrainAsync(worker);
        try
        {
            await slow.Reached;
            _host.Now += PastTheStaleLimit;
            using var other = Worker(stack);
            await SweepThenDrainAsync(other).WaitAsync(Patience);
            (await ReadAsync(jobId)).Phase.Should().Be(ExportPhase.Running, "its build is still at work");
        }
        finally
        {
            slow.Release();
        }

        await building.WaitAsync(Patience);

        var state = await ReadAsync(jobId);
        state.Phase.Should().Be(ExportPhase.Done);
        FilesOf(jobId).Should().Equal(state.StorageKey);
        (await AnnouncementsAsync(jobId)).Should().Be(1);
    }

    [Fact]
    public async Task ABuildThatLostItsConnection_LeavesTheJobAndTheFileOfTheNextWorkerAlone()
    {
        var (stack, jobId) = await StartAsync();
        var cutOff = new Hold();
        var next = new Hold();
        var holds = new Queue<Hold>([cutOff, next]);
        var keys = new List<string>();
        _storage.Stored = key =>
        {
            if (!IsOf(key, jobId)) return Task.CompletedTask;
            keys.Add(key);
            return holds.Dequeue().WaitAsync();
        };

        using var worker = Worker(stack);
        using var other = Worker(stack);
        IServiceScope? scope = null;
        var building = DrainAsync(worker, s => scope = s);
        var rebuilding = Task.CompletedTask;
        try
        {
            await cutOff.Reached;
            await CutConnectionAsync(scope!);
            _host.Now += PastTheStaleLimit;
            rebuilding = SweepThenDrainAsync(other);
            await next.Reached;

            // The first worker wakes up while the second one still builds.
            cutOff.Release();
            await building.WaitAsync(Patience);
            (await ReadAsync(jobId)).Phase.Should().Be(ExportPhase.Running, "the job is the second worker's now");
        }
        finally
        {
            cutOff.Release();
            next.Release();
        }

        await rebuilding.WaitAsync(Patience);

        var state = await ReadAsync(jobId);
        state.Phase.Should().Be(ExportPhase.Done);
        state.StorageKey.Should().Be(keys[1]);
        FilesOf(jobId).Should().Equal(state.StorageKey);
        (await AnnouncementsAsync(jobId)).Should().Be(1);
    }

    [Fact]
    public async Task ABuildWhoseCommitDidNotHappen_FailsWithNoFile()
    {
        var (stack, jobId) = await StartAsync();
        var fault = new CommitFault(happens: false);
        _storage.Stored = key => { fault.Armed = IsOf(key, jobId); return Task.CompletedTask; };

        using var worker = Worker(stack, faults: fault);
        await DrainAsync(worker);

        var state = await ReadAsync(jobId);
        state.Should().Be(new ExportState(ExportPhase.Failed, null, "error"));
        FilesOf(jobId).Should().BeEmpty();
    }

    [Fact]
    public async Task ABuildWhoseCommitHappenedButReportedAnError_KeepsItsFile()
    {
        var (stack, jobId) = await StartAsync();
        var fault = new CommitFault(happens: true);
        _storage.Stored = key => { fault.Armed = IsOf(key, jobId); return Task.CompletedTask; };

        using var worker = Worker(stack, faults: fault);
        await DrainAsync(worker);

        var state = await ReadAsync(jobId);
        state.Phase.Should().Be(ExportPhase.Done);
        FilesOf(jobId).Should().Equal(state.StorageKey);
        (await AnnouncementsAsync(jobId)).Should().Be(1);
    }

    private async Task<(OrgStack Stack, Guid JobId)> StartAsync()
    {
        var stack = await _host.SeedWorkspaceAsync();
        return (stack, await QueueAsync(stack));
    }

    /// <summary>One worker process on the worker login (row-level security applies), with its own tenant context, over the shared storage.</summary>
    private ServiceProvider Worker(OrgStack stack, bool mayRead = true, params IInterceptor[] faults) =>
        _host.CreateProvider(stack.AccountId, stack.OwnerId, services =>
        {
            services.AddSingleton<IStorageService>(_storage);
            AddRunner(services, mayRead);
            services.AddScoped(sp => PostgresTestContainer.CreateContextFor(
                _host.Database.WorkerConnectionString, sp.GetRequiredService<ICurrentTenantContext>(), faults));
        });

    private async Task DrainAsync(IServiceProvider worker, Action<IServiceScope>? pass = null)
    {
        while (true)
        {
            using var scope = worker.CreateScope();
            pass?.Invoke(scope);
            if (!await RunNextAsync(scope.ServiceProvider)) return;
        }
    }

    private async Task SweepThenDrainAsync(IServiceProvider worker)
    {
        using (var scope = worker.CreateScope())
            await SweepAsync(scope.ServiceProvider);
        await DrainAsync(worker);
    }

    /// <summary>The process ends right after the file was stored: nothing of the runner runs again, and its connection closes.</summary>
    private async Task DieAfterStoringAsync(OrgStack stack, Guid jobId)
    {
        var never = new Hold();
        _storage.Stored = key => IsOf(key, jobId) ? never.WaitAsync() : Task.CompletedTask;
        using var worker = Worker(stack);
        IServiceScope? scope = null;
        _ = DrainAsync(worker, s => scope = s);
        await never.Reached;
        scope!.Dispose();
        _storage.Stored = null;

        (await ReadAsync(jobId)).Phase.Should().Be(ExportPhase.Running);
        FilesOf(jobId).Should().ContainSingle();
    }

    /// <summary>The server ends the worker's database session while the worker itself goes on.</summary>
    private async Task CutConnectionAsync(IServiceScope scope)
    {
        var connection = (NpgsqlConnection)scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.GetDbConnection();
        await _host.ReadAsync(c => c.Database.SqlQuery<bool>($"SELECT pg_terminate_backend({connection.ProcessID}, 10000) AS \"Value\"").SingleAsync());
    }

    private static bool IsOf(string key, Guid jobId) => key.Contains(jobId.ToString("N"), StringComparison.Ordinal);

    private IEnumerable<string> FilesOf(Guid jobId) => _storage.Files.Keys.Where(k => IsOf(k, jobId));

    /// <summary>A point a worker is held at until the test lets it go.</summary>
    private sealed class Hold
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task.WaitAsync(Patience);

        public Task WaitAsync()
        {
            _reached.TrySetResult();
            return _released.Task;
        }

        public void Release() => _released.TrySetResult();
    }

    /// <summary>The next commit after it is armed reports an error: before it reaches the server, or after the server made it.</summary>
    private sealed class CommitFault(bool happens) : DbTransactionInterceptor
    {
        public bool Armed { get; set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (!happens) Fail();
            return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (happens) Fail();
            return base.TransactionCommittedAsync(transaction, eventData, cancellationToken);
        }

        private void Fail()
        {
            if (!Armed) return;
            Armed = false;
            throw new TimeoutException("The database did not answer the commit in time.");
        }
    }
}
