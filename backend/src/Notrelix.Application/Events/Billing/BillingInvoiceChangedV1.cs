namespace Notrelix.Application.Events.Billing;

/// <summary>An invoice was issued, paid, voided or a payment of it failed. It carries no amount and nothing of the provider.</summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Account)]
[EventName("billing.invoice-changed", Version = 1)]
public sealed record BillingInvoiceChangedV1(
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    Guid InvoiceId,
    string Change,
    Guid CorrelationId,
    Guid? CausationId = null,
    DateTimeOffset OccurredAt = default
) : IntegrationEvent(
    eventId: EventId,
    messageName: "billing.invoice-changed",
    schemaVersion: 1,
    correlationId: CorrelationId,
    sourceEventId: null,
    accountId: AccountId,
    workspaceId: WorkspaceId,
    actorUserId: null,
    causationId: CausationId,
    occurredAt: OccurredAt
);
