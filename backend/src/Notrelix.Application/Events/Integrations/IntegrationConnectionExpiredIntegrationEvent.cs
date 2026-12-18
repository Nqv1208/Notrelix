namespace Notrelix.Application.Events.Integrations;

/// <summary>
/// A connection's grant ended and the provider needs authorizing again. Collaboration consumes it to tell the
/// workspace's admins and the person who connected it, once per outage. It carries no token, scope or provider text.
/// </summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("integrations.integration-connection-expired", Version = 1)]
public sealed record IntegrationConnectionExpiredIntegrationEvent(
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    Guid ConnectionId,
    Guid CorrelationId,
    Guid? ActorUserId = null,
    Guid? CausationId = null,
    DateTimeOffset OccurredAt = default
) : IntegrationEvent(
    eventId: EventId,
    messageName: "integrations.integration-connection-expired",
    schemaVersion: 1,
    correlationId: CorrelationId,
    sourceEventId: null,
    accountId: AccountId,
    workspaceId: WorkspaceId,
    actorUserId: ActorUserId,
    causationId: CausationId,
    occurredAt: OccurredAt);
