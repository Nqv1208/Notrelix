using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Notrelix.Integration.Tests.Exports;

/// <summary>A point a worker is held at until the test lets it go.</summary>
internal sealed class Hold
{
    /// <summary>How long a test waits for a worker before it fails.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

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
internal sealed class CommitFault(bool happens) : DbTransactionInterceptor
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
