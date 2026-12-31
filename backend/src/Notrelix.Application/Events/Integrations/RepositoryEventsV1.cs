namespace Notrelix.Application.Events.Integrations;

/// <summary>A verified, stored GitHub delivery to handle under its tenant. The payload stays encrypted on the receipt.</summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("integrations.repository-webhook-received", Version = 1)]
public sealed record RepositoryWebhookReceivedV1(
    Guid EventId,
    Guid ReceiptId,
    Guid RepositoryId,
    string ProviderEventName,
    Guid AccountIdValue,
    Guid WorkspaceIdValue,
    DateTimeOffset OccurredAt,
    Guid CorrelationId)
    : IntegrationEvent(
        EventId, "integrations.repository-webhook-received", 1, CorrelationId, null,
        AccountIdValue, WorkspaceIdValue, actorUserId: null, causationId: null, occurredAt: OccurredAt);

/// <summary>
/// The Integrations-owned fact other contexts consume (AUT-032): something happened in a linked repository.
/// It carries identifiers and the event type only, never provider text.
/// </summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("integrations.provider-event-received", Version = 1)]
public sealed record ProviderEventReceivedV1(
    Guid EventId,
    Guid RepositoryId,
    string Kind,
    Guid AccountIdValue,
    Guid WorkspaceIdValue,
    DateTimeOffset OccurredAt,
    Guid CorrelationId)
    : IntegrationEvent(
        EventId, "integrations.provider-event-received", 1, CorrelationId, null,
        AccountIdValue, WorkspaceIdValue, actorUserId: null, causationId: null, occurredAt: OccurredAt);
