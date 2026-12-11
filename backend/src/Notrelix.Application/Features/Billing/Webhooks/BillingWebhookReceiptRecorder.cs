using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.BillingEvents;

namespace Notrelix.Application.Features.Billing.Webhooks;

/// <summary>
/// Writes one receipt. A provider event id already stored is answered as <see cref="BillingReceiptOutcome.Duplicate"/>:
/// a replay is found by the pre-check, and a concurrent delivery by the unique index (the only unique key on the table
/// besides the row id). The insert runs in the caller's unit of work, so a duplicate changes nothing. An event type with
/// no mapping is kept and marked ignored in the same save. Applying a known event to billing state is a later step.
/// </summary>
public sealed class BillingWebhookReceiptRecorder(IBillingDbContext billing, IDateTimeProvider clock)
{
    public async Task<BillingReceiptOutcome> RecordAsync(VerifiedBillingEvent verifiedEvent, CancellationToken cancellationToken)
    {
        var mapped = BillingEventTypeMap.Map(verifiedEvent.ProviderEventType);
        var receivedAt = clock.UtcNow;
        var receipt = BillingEvent.Record(
            verifiedEvent.ProviderEventId,
            verifiedEvent.ProviderEventType,
            mapped ?? BillingEventType.Unmapped,
            JsonValue.Create(verifiedEvent.RawBody),
            verifiedEvent.ProviderCreatedAt,
            verifiedEvent.ObjectId,
            receivedAt);
        if (mapped is null) receipt.MarkIgnored(null, receivedAt);

        var stored = await billing.BillingEvents.AsNoTracking()
            .AnyAsync(e => e.ProviderEventId == verifiedEvent.ProviderEventId, cancellationToken);
        if (stored) return BillingReceiptOutcome.Duplicate;

        billing.BillingEvents.Add(receipt);
        try
        {
            await billing.SaveChangesAsync(cancellationToken);
            return BillingReceiptOutcome.Stored;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return BillingReceiptOutcome.Duplicate;
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        (ex.InnerException?.Message ?? ex.Message).Contains("23505", StringComparison.Ordinal)
        || (ex.InnerException?.Message ?? ex.Message).Contains("duplicate key", StringComparison.OrdinalIgnoreCase);
}
