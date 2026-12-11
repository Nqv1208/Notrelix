using Notrelix.Application.Features.Billing.Webhooks;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Webhooks;

/// <summary>
/// Stores a verified delivery as a receipt through the owner-defined <c>ops.record_billing_webhook_receipt</c> function
/// (migration 040), on the application connection. The function keys the insert on the provider event id: a replay or a
/// concurrent duplicate answers 'Duplicate' and changes nothing. The raw body is passed as the payload itself, not as a
/// JSON string of it.
/// </summary>
internal sealed class BoundedBillingWebhookReceiptStore(
    ApplicationDbContext context,
    BillingWebhookReceiptRecorder recorder) : IBillingWebhookReceiptStore
{
    public async Task<BillingReceiptOutcome> StoreAsync(VerifiedBillingEvent verifiedEvent, CancellationToken cancellationToken)
    {
        var receipt = recorder.Describe(verifiedEvent);

        var answer = await context.Database
            .SqlQuery<string>($"""
                SELECT ops.record_billing_webhook_receipt(
                    {receipt.Id}, {receipt.ProviderEventId}, {receipt.ProviderEventType}, {receipt.Type.ToString()},
                    {receipt.Status.ToString()}, {receipt.ObjectId}, {verifiedEvent.RawBody}::jsonb,
                    {receipt.ProviderCreatedAt}, {receipt.ReceivedAt}) AS "Value"
                """)
            .SingleAsync(cancellationToken);

        return answer switch
        {
            "Stored" => BillingReceiptOutcome.Stored,
            "Duplicate" => BillingReceiptOutcome.Duplicate,
            _ => throw new InvalidOperationException($"Unexpected receipt answer '{answer}'."),
        };
    }
}
