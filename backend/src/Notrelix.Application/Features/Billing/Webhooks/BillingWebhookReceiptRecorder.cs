using Notrelix.Domain.Billing.BillingEvents;

namespace Notrelix.Application.Features.Billing.Webhooks;

/// <summary>
/// Describes the receipt of one verified delivery as an unsaved <see cref="BillingEvent"/>: the event type is mapped, and an
/// unmapped type is kept and marked ignored. Storing it, and the duplicate check, belong to the store (the bounded function of
/// migration 040). Applying a known event to billing state is a later step.
/// </summary>
public sealed class BillingWebhookReceiptRecorder(IDateTimeProvider clock)
{
    public BillingEvent Describe(VerifiedBillingEvent verifiedEvent)
    {
        var mapped = BillingEventTypeMap.Map(verifiedEvent.ProviderEventType);
        var receivedAt = clock.UtcNow;
        var receipt = BillingEvent.Record(
            verifiedEvent.ProviderEventId,
            verifiedEvent.ProviderEventType,
            mapped ?? BillingEventType.Unmapped,
            JsonValue.Create(BillingReceiptPayload.For(mapped, verifiedEvent.RawBody)),
            verifiedEvent.ProviderCreatedAt,
            verifiedEvent.ObjectId,
            receivedAt);
        if (mapped is null) receipt.MarkIgnored(null, receivedAt);
        return receipt;
    }
}
