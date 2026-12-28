namespace Notrelix.Application.Events.Integrations;

/// <summary>
/// What the Integrations page of a workspace shows has changed: a connection, its permissions or its calendar sync. The
/// consumer turns it into a notify-only frame for the people who manage integrations, and their page reads again over REST,
/// so the fact names the workspace and nothing about the connection.
/// </summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("integrations.integration-connection-changed", Version = 1)]
public sealed record IntegrationConnectionChangedV1(
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    Guid CorrelationId,
    Guid? ActorUserId = null,
    Guid? CausationId = null,
    DateTimeOffset OccurredAt = default
) : IntegrationEvent(
    eventId: EventId,
    messageName: "integrations.integration-connection-changed",
    schemaVersion: 1,
    correlationId: CorrelationId,
    sourceEventId: null,
    accountId: AccountId,
    workspaceId: WorkspaceId,
    actorUserId: ActorUserId,
    causationId: CausationId,
    occurredAt: OccurredAt
);
