using System.Buffers.Binary;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Documents.Collab;

/// <summary>
/// <c>pg_advisory_xact_lock</c> on the request transaction for the update log of one page, in its own key
/// namespace so a block save and a collab append of the same page do not wait on each other unless they must.
/// </summary>
public sealed class PostgresPageCollabWriteLock : IPageCollabWriteLock
{
    private readonly ApplicationDbContext _context;

    public PostgresPageCollabWriteLock(ApplicationDbContext context) => _context = context;

    public async Task AcquireAsync(Guid pageId, CancellationToken cancellationToken)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "The page collab lock must be acquired inside the active request transaction.");
        }

        var key = ComputeKey(pageId);
        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
    }

    /// <summary>The first 8 bytes of SHA-256 of "documents.page-collab:&lt;page-guid-N&gt;", read big-endian.</summary>
    public static long ComputeKey(Guid pageId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"documents.page-collab:{pageId:N}"));
        return BinaryPrimitives.ReadInt64BigEndian(hash);
    }
}
