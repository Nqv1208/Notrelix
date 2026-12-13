using Notrelix.Infrastructure.Messaging;

namespace Notrelix.Infrastructure.Data.Messaging;

/// <summary>
/// Raw SQL because the cursor move is a conditional upsert (GREATEST on conflict) and the park is an insert that must not
/// fail on a duplicate; EF cannot express either. Every statement is a single autocommit write, and the three tables are
/// worker-only under row-level security, so this store runs over the worker login of the consume scope or the sweeper.
/// </summary>
internal sealed class PostgresOrderedStreamStore : IOrderedStreamStore
{
    private readonly ApplicationDbContext _context;

    public PostgresOrderedStreamStore(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<long> GetCursorAsync(string consumerName, string streamKey, CancellationToken cancellationToken)
    {
        var rows = await _context.Database.SqlQueryRaw<long>(
                "SELECT last_version AS \"Value\" FROM messaging.consumer_stream_cursors WHERE consumer_name = {0} AND stream_key = {1}",
                consumerName, streamKey)
            .ToListAsync(cancellationToken);
        return rows.Count == 0 ? 0 : rows[0];
    }

    public Task AdvanceAsync(string consumerName, string streamKey, long version, DateTimeOffset now, CancellationToken cancellationToken) =>
        _context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO messaging.consumer_stream_cursors (consumer_name, stream_key, last_version, updated_at)
            VALUES ({0}, {1}, {2}, {3})
            ON CONFLICT (consumer_name, stream_key) DO UPDATE
            SET last_version = GREATEST(messaging.consumer_stream_cursors.last_version, EXCLUDED.last_version),
                updated_at = EXCLUDED.updated_at
            """,
            [consumerName, streamKey, version, now], cancellationToken);

    public async Task<ParkOutcome> ParkAsync(ParkedEventRecord parked, int maxParkedPerStream, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The cap is soft under concurrency (two racing parks may both pass it by one); the gap timeout bounds the rest.
        var parkedNow = (await _context.Database.SqlQueryRaw<long>(
                "SELECT count(*) AS \"Value\" FROM messaging.parked_events WHERE consumer_name = {0} AND stream_key = {1} AND status = 'Parked'",
                parked.ConsumerName, parked.StreamKey)
            .ToListAsync(cancellationToken)).Single();
        var overCap = parkedNow >= maxParkedPerStream;

        var inserted = await _context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO messaging.parked_events (
                consumer_name, stream_key, stream_version, event_id, message_name, schema_version, workspace_id,
                payload_json, status, dead_letter_reason, parked_at, dead_lettered_at)
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}, NULLIF({6}, '')::uuid, {7}::jsonb, {8}, NULLIF({9}, ''), {10},
                    CASE WHEN {8} = 'DeadLetter' THEN {10} END)
            ON CONFLICT (consumer_name, stream_key, stream_version) DO NOTHING
            """,
            [
                parked.ConsumerName, parked.StreamKey, parked.StreamVersion, parked.EventId, parked.MessageName,
                parked.SchemaVersion, parked.WorkspaceId?.ToString() ?? "", parked.PayloadJson,
                overCap ? MessagingParkedEvent.StatusDeadLetter : MessagingParkedEvent.StatusParked,
                overCap ? ParkedEventDeadLetterReasons.ParkedCapExceeded : "",
                now,
            ],
            cancellationToken);

        return inserted == 0 ? ParkOutcome.AlreadyParked : overCap ? ParkOutcome.CapExceeded : ParkOutcome.Parked;
    }

    private sealed class ParkedRow
    {
        public Guid EventId { get; set; }
        public string MessageName { get; set; } = null!;
        public int SchemaVersion { get; set; }
        public Guid? WorkspaceId { get; set; }
        public string PayloadJson { get; set; } = null!;
    }

    public async Task<ParkedEventRecord?> FindParkedAsync(string consumerName, string streamKey, long version, CancellationToken cancellationToken)
    {
        var rows = await _context.Database.SqlQueryRaw<ParkedRow>(
                """
                SELECT event_id, message_name, schema_version, workspace_id, payload_json::text AS payload_json
                FROM messaging.parked_events
                WHERE consumer_name = {0} AND stream_key = {1} AND stream_version = {2} AND status = 'Parked'
                """,
                consumerName, streamKey, version)
            .ToListAsync(cancellationToken);
        return rows.Count == 0
            ? null
            : new ParkedEventRecord(consumerName, streamKey, version, rows[0].EventId, rows[0].MessageName, rows[0].SchemaVersion, rows[0].WorkspaceId, rows[0].PayloadJson);
    }

    public Task DeleteParkedAsync(string consumerName, string streamKey, long version, CancellationToken cancellationToken) =>
        _context.Database.ExecuteSqlRawAsync(
            "DELETE FROM messaging.parked_events WHERE consumer_name = {0} AND stream_key = {1} AND stream_version = {2} AND status = 'Parked'",
            [consumerName, streamKey, version], cancellationToken);

    public Task<int> DeadLetterExpiredAsync(DateTimeOffset parkedBefore, DateTimeOffset now, CancellationToken cancellationToken) =>
        _context.Database.ExecuteSqlRawAsync(
            """
            UPDATE messaging.parked_events
            SET status = 'DeadLetter', dead_letter_reason = {0}, dead_lettered_at = {1}
            WHERE status = 'Parked' AND parked_at < {2}
            """,
            [ParkedEventDeadLetterReasons.GapTimeout, now, parkedBefore], cancellationToken);
}
