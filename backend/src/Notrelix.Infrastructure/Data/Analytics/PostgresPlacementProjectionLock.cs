using System.Buffers.Binary;
using Notrelix.Application.Features.Analytics.Abstractions;

namespace Notrelix.Infrastructure.Data.Analytics;

/// <summary>
/// PostgreSQL implementation of <see cref="IPlacementProjectionLock"/> with transaction-scoped advisory locks on the
/// connection of the already-open transaction. The transactions that use it run READ COMMITTED, so a read made after the
/// lock is granted sees everything the previous holder committed. A hash collision only over-serializes.
/// </summary>
public sealed class PostgresPlacementProjectionLock : IPlacementProjectionLock
{
    private readonly ApplicationDbContext _context;

    public PostgresPlacementProjectionLock(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task AcquireItemAsync(Guid workspaceId, Guid itemId, CancellationToken cancellationToken)
    {
        EnsureTransaction();
        // Workspace first, then item: a rebuild takes only the workspace, so the two can never wait on each other.
        var workspaceKey = ComputeKey("workspace", workspaceId);
        var itemKey = ComputeKey("item", itemId);
        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared({workspaceKey})", cancellationToken);
        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({itemKey})", cancellationToken);
    }

    public async Task AcquireWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        EnsureTransaction();
        var workspaceKey = ComputeKey("workspace", workspaceId);
        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({workspaceKey})", cancellationToken);
    }

    private void EnsureTransaction()
    {
        if (_context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("The placement projection lock must be acquired inside an active transaction.");
    }

    /// <summary>The first 8 bytes, read big-endian, of the SHA-256 of "analytics.placement:&lt;kind&gt;:&lt;guid-N&gt;".</summary>
    private static long ComputeKey(string kind, Guid id) =>
        BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes($"analytics.placement:{kind}:{id:N}")));
}
