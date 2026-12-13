using Notrelix.Infrastructure.Messaging;
namespace Notrelix.Infrastructure.Data.Messaging;

/// <summary>
/// Hands the outbox rows of ordered streams their contiguous versions. One call to <c>ops.next_stream_versions</c> per stream
/// reserves the versions of every row of that stream in this save; the function locks the stream's counter row until the
/// producing transaction ends, so two writers of one aggregate take versions in commit order and a rolled-back save returns its
/// versions. Outside a transaction the reservation commits alone and a failed save leaves a gap, which the consumer's gap
/// timeout then reports (see OrderedDeliveryOptions).
/// </summary>
internal static class StreamVersionAllocator
{
    internal sealed record Pending(MessagingOutboxMessage Message, string AggregateType, Guid AggregateId, Guid AccountId, Guid WorkspaceId);

    private const string Sql = "SELECT ops.next_stream_versions({0}, {1}, {2}, {3}) AS \"Value\"";

    public static async Task AllocateAsync(DbContext context, IReadOnlyList<Pending> pending, CancellationToken cancellationToken)
    {
        foreach (var stream in pending.GroupBy(p => OrderedStreamResolver.StreamKey(p.AggregateType, p.AggregateId)))
        {
            var rows = stream.ToList();
            var last = (await context.Database
                .SqlQueryRaw<long>(Sql, stream.Key, rows[0].AccountId, rows[0].WorkspaceId, rows.Count)
                .ToListAsync(cancellationToken)).Single();
            Assign(stream.Key, rows, last);
        }
    }

    public static void Allocate(DbContext context, IReadOnlyList<Pending> pending)
    {
        foreach (var stream in pending.GroupBy(p => OrderedStreamResolver.StreamKey(p.AggregateType, p.AggregateId)))
        {
            var rows = stream.ToList();
            var last = context.Database
                .SqlQueryRaw<long>(Sql, stream.Key, rows[0].AccountId, rows[0].WorkspaceId, rows.Count)
                .ToList().Single();
            Assign(stream.Key, rows, last);
        }
    }

    private static void Assign(string streamKey, List<Pending> rows, long last)
    {
        var version = last - rows.Count;
        foreach (var row in rows)
            row.Message.AssignStream(row.AggregateType, row.AggregateId, streamKey, ++version);
    }
}
