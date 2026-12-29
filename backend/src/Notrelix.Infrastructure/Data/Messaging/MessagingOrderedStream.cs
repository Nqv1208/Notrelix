namespace Notrelix.Infrastructure.Data.Messaging;

/// <summary>
/// Last stream version handed out for one stream (the aggregate id). Written only by
/// <c>ops.next_stream_versions</c> in the producing transaction, so a version is visible only if its
/// outbox row commits with it.
/// </summary>
public sealed class MessagingStreamSequence
{
    public string StreamKey { get; private set; } = null!;
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public long LastVersion { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private MessagingStreamSequence() { }
}

/// <summary>Highest stream version one consumer endpoint has applied for one stream.</summary>
public sealed class MessagingStreamCursor
{
    public string ConsumerName { get; private set; } = null!;
    public string StreamKey { get; private set; } = null!;
    public long LastVersion { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private MessagingStreamCursor() { }
}

/// <summary>
/// An event that arrived before its predecessor. It waits here until the gap closes (then it is sent back to the
/// consumer's own endpoint) or the gap timeout dead-letters it with a reason.
/// </summary>
public sealed class MessagingParkedEvent
{
    public const string StatusParked = "Parked";
    public const string StatusDeadLetter = "DeadLetter";

    public string ConsumerName { get; private set; } = null!;
    public string StreamKey { get; private set; } = null!;
    public long StreamVersion { get; private set; }
    public Guid EventId { get; private set; }
    public string MessageName { get; private set; } = null!;
    public int SchemaVersion { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public System.Text.Json.JsonDocument PayloadJson { get; private set; } = null!;
    public string Status { get; private set; } = StatusParked;
    public string? DeadLetterReason { get; private set; }
    public DateTimeOffset ParkedAt { get; private set; }
    public DateTimeOffset? DeadLetteredAt { get; private set; }

    private MessagingParkedEvent() { }
}
