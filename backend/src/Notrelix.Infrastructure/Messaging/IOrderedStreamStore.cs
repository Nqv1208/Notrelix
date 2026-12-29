namespace Notrelix.Infrastructure.Messaging;

public enum ParkOutcome
{
    Parked = 1,
    AlreadyParked = 2,

    /// <summary>The per-stream cap was reached; the event was stored as a dead letter with its reason.</summary>
    CapExceeded = 3,
}

public sealed record ParkedEventRecord(
    string ConsumerName,
    string StreamKey,
    long StreamVersion,
    Guid EventId,
    string MessageName,
    int SchemaVersion,
    Guid? WorkspaceId,
    string PayloadJson);

public static class ParkedEventDeadLetterReasons
{
    public const string GapTimeout = "GapTimeout";
    public const string ParkedCapExceeded = "ParkedCapExceeded";
}

/// <summary>Durable per-consumer cursor and parked-event store of ordered delivery. Runs under the worker login.</summary>
public interface IOrderedStreamStore
{
    /// <summary>The highest version the consumer applied for the stream; 0 when it applied none.</summary>
    Task<long> GetCursorAsync(string consumerName, string streamKey, CancellationToken cancellationToken);

    /// <summary>Moves the cursor forward; never backwards.</summary>
    Task AdvanceAsync(string consumerName, string streamKey, long version, DateTimeOffset now, CancellationToken cancellationToken);

    Task<ParkOutcome> ParkAsync(ParkedEventRecord parked, int maxParkedPerStream, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The parked (not dead-lettered) event at exactly this version, if any.</summary>
    Task<ParkedEventRecord?> FindParkedAsync(string consumerName, string streamKey, long version, CancellationToken cancellationToken);

    Task DeleteParkedAsync(string consumerName, string streamKey, long version, CancellationToken cancellationToken);

    /// <summary>Dead-letters every event parked before the cutoff with reason GapTimeout. Returns how many.</summary>
    Task<int> DeadLetterExpiredAsync(DateTimeOffset parkedBefore, DateTimeOffset now, CancellationToken cancellationToken);
}
