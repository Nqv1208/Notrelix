namespace Notrelix.Domain.Billing.BillingEvents;

/// <summary>
/// One provider webhook delivery, kept as received. Platform-wide: it belongs to no account or workspace, and only the
/// background login writes it. The provider event id is unique, so a duplicate delivery never creates a second receipt.
/// The raw payload is retained for diagnosis; its retention period is not yet decided and must be set before real traffic.
/// </summary>
public class BillingEvent : AggregateRoot
{
    public string ProviderEventId { get; private set; } = null!;
    public string ProviderEventType { get; private set; } = null!;
    public BillingEventType Type { get; private set; }
    public BillingEventStatus Status { get; private set; }
    public string? ObjectId { get; private set; }
    public JsonValue RawData { get; private set; } = null!;
    public DateTimeOffset ProviderCreatedAt { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public string? Error { get; private set; }

    /// <summary>How many times the event was parked for a missing object. Reaching the cap fails it.</summary>
    public int ParkAttempts { get; private set; }

    private BillingEvent() : base() { }

    public static BillingEvent Record(
        string providerEventId,
        string providerEventType,
        BillingEventType type,
        JsonValue rawData,
        DateTimeOffset providerCreatedAt,
        string? objectId,
        DateTimeOffset receivedAt)
    {
        Guard.NotNullOrWhiteSpace(providerEventId);
        Guard.NotNullOrWhiteSpace(providerEventType);
        Guard.NotNull(rawData);

        var receipt = new BillingEvent
        {
            ProviderEventId = providerEventId,
            ProviderEventType = providerEventType,
            Type = type,
            Status = BillingEventStatus.Received,
            ObjectId = string.IsNullOrWhiteSpace(objectId) ? null : objectId,
            RawData = rawData,
            ProviderCreatedAt = providerCreatedAt,
            ReceivedAt = receivedAt
        };
        receipt.SetAuditOnCreate(null, receivedAt);
        return receipt;
    }

    public void MarkProcessed(Guid? updatedBy, DateTimeOffset processedAt)
    {
        if (Status is not (BillingEventStatus.Received or BillingEventStatus.Parked)) return;

        var pending = PrepareAuditUpdate(updatedBy, processedAt);
        Status = BillingEventStatus.Processed;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    public void MarkFailed(string error, Guid? updatedBy, DateTimeOffset failedAt)
    {
        if (Status is BillingEventStatus.Failed or BillingEventStatus.Processed or BillingEventStatus.Superseded) return;

        var pending = PrepareAuditUpdate(updatedBy, failedAt);
        Status = BillingEventStatus.Failed;
        Error = error;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>The event is older than the last applied event of its subscription: it stays on record and changes nothing.</summary>
    public void MarkSuperseded(Guid? updatedBy, DateTimeOffset at)
    {
        if (Status is not (BillingEventStatus.Received or BillingEventStatus.Parked)) return;

        var pending = PrepareAuditUpdate(updatedBy, at);
        Status = BillingEventStatus.Superseded;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>Waits for the object the event refers to. Each park counts toward the retry cap.</summary>
    public void MarkParked(string reason, Guid? updatedBy, DateTimeOffset at)
    {
        if (Status is not (BillingEventStatus.Received or BillingEventStatus.Parked)) return;

        var pending = PrepareAuditUpdate(updatedBy, at);
        Status = BillingEventStatus.Parked;
        ParkAttempts++;
        Error = reason;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>Ignores a receipt. The system writes this with no actor (<c>null</c>), since no person caused it.</summary>
    public void MarkIgnored(Guid? updatedBy, DateTimeOffset ignoredAt)
    {
        if (Status != BillingEventStatus.Received) return;

        var pending = PrepareAuditUpdate(updatedBy, ignoredAt);
        Status = BillingEventStatus.Ignored;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }
}
