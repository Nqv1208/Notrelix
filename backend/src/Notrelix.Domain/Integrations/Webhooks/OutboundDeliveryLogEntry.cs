namespace Notrelix.Domain.Integrations.Webhooks;

/// <summary>Where one outbound webhook delivery stands, as the member reads it in the delivery log (UC-INT-F05).</summary>
public enum OutboundDeliveryStatus
{
    /// <summary>Recorded, no attempt has reached the receiver yet.</summary>
    Pending,

    /// <summary>An attempt failed in a way another attempt may fix; another attempt is queued.</summary>
    Retrying,

    /// <summary>The receiver answered 2xx.</summary>
    Sent,

    /// <summary>The attempt budget is used up, or another attempt cannot help. Visible to the member.</summary>
    Failed,

    /// <summary>The delivery was never sent because its connection was paused, revoked or deleted (UC-INT-L02).</summary>
    Skipped,
}

/// <summary>Why the last attempt did not reach the receiver. Never the receiver's body, a header or a secret.</summary>
public enum OutboundDeliveryFailureClass
{
    /// <summary>The receiver answered with a 4xx that another attempt cannot fix.</summary>
    ReceiverRejected,

    /// <summary>The receiver answered with a 5xx.</summary>
    ReceiverError,

    /// <summary>The receiver answered 429 or 425 (provider rate limit).</summary>
    RateLimited,

    /// <summary>The receiver did not answer in time.</summary>
    Timeout,

    /// <summary>The receiver could not be reached.</summary>
    Unreachable,

    /// <summary>The address points to a network the webhook may not reach.</summary>
    AddressRefused,

    /// <summary>The connection has no signing secret to sign the delivery with.</summary>
    SecretMissing,

    /// <summary>The provider may or may not have processed the call (a timeout, a dropped answer, a 5xx). Never sent again.</summary>
    OutcomeUnknown,

    /// <summary>The provider grant does not carry the scope the message needs (a Slack connection without chat:write).</summary>
    ScopeMissing,

    /// <summary>The provider refused the grant (revoked, expired or reauthorization needed); the member reconnects.</summary>
    GrantRefused,
}

/// <summary>Why a queued delivery was skipped instead of sent (UC-INT-L02).</summary>
public enum OutboundDeliverySkipReason
{
    ConnectionPaused,
    ConnectionRevoked,
    ConnectionDeleted,
    ConnectionMissing,

    /// <summary>The Account is suspended or closed: nothing leaves a read-only Account (stable code <c>account.suspended</c>).</summary>
    AccountSuspended,

    /// <summary>The person who connected the webhook is no longer a member: the delivery runs as them, so it does not run.</summary>
    ConnectorRemoved,

    /// <summary>The stored configuration has a discriminator or schema version this build does not know, so it is not used (fails closed).</summary>
    ConfigurationUnsupported,

    /// <summary>The access token is past its expiry and no renewal has succeeded; the member reconnects.</summary>
    ConnectionExpired,

    /// <summary>The connection is in Error or another state that does not send (a grant problem).</summary>
    ConnectionNotActive,
}

public static class OutboundDeliverySkipReasonCodes
{
    /// <summary>The code the delivery log shows; the Account reason is the shared stable code, the others keep their name.</summary>
    public static string Code(this OutboundDeliverySkipReason reason) =>
        reason == OutboundDeliverySkipReason.AccountSuspended ? "account.suspended" : reason.ToString();
}

/// <summary>
/// One row of the delivery log for an outgoing webhook connection. It keeps the delivery identity, the event
/// type, the attempt count, the last response status and the failure class. It never keeps the payload, the
/// receiver's body, a header value or a secret, and it survives a disconnect so the history stays readable.
/// The one exception is a delivery that waits for a receiver's Retry-After: the message is kept only
/// until that wait ends and the next attempt is sent, and it is cleared as soon as the delivery settles.
/// </summary>
public class OutboundDeliveryLogEntry : Entity, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid ConnectionId { get; private set; }
    public string EventType { get; private set; } = null!;
    public OutboundDeliveryStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public int? ResponseStatusCode { get; private set; }
    public OutboundDeliveryFailureClass? FailureClass { get; private set; }
    public OutboundDeliverySkipReason? SkipReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }

    /// <summary>The earliest time the next attempt may be sent after a Retry-After wait; null when no wait is pending.</summary>
    public DateTimeOffset? NextAttemptAt { get; private set; }

    /// <summary>The event payload to send again, kept only while a Retry-After wait is pending.</summary>
    public string? RetryPayloadJson { get; private set; }

    /// <summary>The occurrence time of the message to send again, kept with <see cref="RetryPayloadJson"/>.</summary>
    public DateTimeOffset? RetryOccurredAt { get; private set; }

    private OutboundDeliveryLogEntry() : base() { }

    /// <summary>The delivery identity is the id, so a redelivered message finds the same row.</summary>
    public static OutboundDeliveryLogEntry Create(
        Guid deliveryId, Guid accountId, Guid workspaceId, Guid connectionId, string eventType, DateTimeOffset createdAt)
    {
        Guard.NotEmpty(deliveryId);
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(connectionId);
        Guard.NotNullOrWhiteSpace(eventType);

        return new OutboundDeliveryLogEntry(deliveryId)
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            ConnectionId = connectionId,
            EventType = eventType.Trim(),
            Status = OutboundDeliveryStatus.Pending,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };
    }

    private OutboundDeliveryLogEntry(Guid id) : base(id) { }

    public bool IsTerminal => Status is OutboundDeliveryStatus.Sent or OutboundDeliveryStatus.Failed or OutboundDeliveryStatus.Skipped;

    /// <summary>Counts the attempt that is starting. A terminal delivery does not change.</summary>
    public void StartAttempt(int attemptNumber, DateTimeOffset at)
    {
        if (IsTerminal) return;
        AttemptCount = Math.Max(AttemptCount, attemptNumber);
        UpdatedAt = at;
    }

    public void RecordDelivered(int statusCode, DateTimeOffset at)
    {
        if (IsTerminal) return;
        Status = OutboundDeliveryStatus.Sent;
        ResponseStatusCode = statusCode;
        FailureClass = null;
        DeliveredAt = at;
        UpdatedAt = at;
        ClearWait();
    }

    /// <summary>A transient failure that the in-process redelivery schedule retries (no receiver wait).</summary>
    public void RecordRetrying(int? statusCode, OutboundDeliveryFailureClass failureClass, DateTimeOffset at)
    {
        if (IsTerminal) return;
        Status = OutboundDeliveryStatus.Retrying;
        ResponseStatusCode = statusCode;
        FailureClass = failureClass;
        UpdatedAt = at;
        ClearWait();
    }

    /// <summary>
    /// A rate-limited answer with a Retry-After: the delivery waits until <paramref name="nextAttemptAt"/> and the sweep
    /// sends the message again then. The payload is kept for that send only.
    /// </summary>
    public void RecordRetryAfter(
        int statusCode, OutboundDeliveryFailureClass failureClass, DateTimeOffset nextAttemptAt,
        string payloadJson, DateTimeOffset occurredAt, DateTimeOffset at)
    {
        if (IsTerminal) return;
        Status = OutboundDeliveryStatus.Retrying;
        ResponseStatusCode = statusCode;
        FailureClass = failureClass;
        NextAttemptAt = nextAttemptAt;
        RetryPayloadJson = payloadJson;
        RetryOccurredAt = occurredAt;
        UpdatedAt = at;
    }

    public void RecordFailed(int? statusCode, OutboundDeliveryFailureClass failureClass, DateTimeOffset at)
    {
        if (IsTerminal) return;
        Status = OutboundDeliveryStatus.Failed;
        ResponseStatusCode = statusCode;
        FailureClass = failureClass;
        UpdatedAt = at;
        ClearWait();
    }

    public void RecordSkipped(OutboundDeliverySkipReason reason, DateTimeOffset at)
    {
        if (IsTerminal) return;
        Status = OutboundDeliveryStatus.Skipped;
        SkipReason = reason;
        UpdatedAt = at;
        ClearWait();
    }

    private void ClearWait()
    {
        NextAttemptAt = null;
        RetryPayloadJson = null;
        RetryOccurredAt = null;
    }
}
