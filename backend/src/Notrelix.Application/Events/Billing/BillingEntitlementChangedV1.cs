namespace Notrelix.Application.Events.Billing;

/// <summary>A grant of a capability changed: granted, limit-changed, disabled, revoked or expired. A consumer asks Billing what now applies.</summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Account)]
[EventName("billing.entitlement-changed", Version = 1)]
public sealed record BillingEntitlementChangedV1(
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    Guid EntitlementId,
    string FeatureCode,
    string Change,
    Guid CorrelationId,
    Guid? CausationId = null,
    DateTimeOffset OccurredAt = default
) : IntegrationEvent(
    eventId: EventId,
    messageName: "billing.entitlement-changed",
    schemaVersion: 1,
    correlationId: CorrelationId,
    sourceEventId: null,
    accountId: AccountId,
    workspaceId: WorkspaceId,
    actorUserId: null,
    causationId: CausationId,
    occurredAt: OccurredAt
);
