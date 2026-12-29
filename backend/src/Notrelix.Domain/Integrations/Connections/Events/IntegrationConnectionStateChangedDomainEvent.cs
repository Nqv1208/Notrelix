namespace Notrelix.Domain.Integrations.Connections.Events;

/// <summary>
/// What a connection shows changed and no other fact says so: it was paused or resumed, its address changed, or its
/// deliveries started or stopped failing or being rate-limited. A delivery that only repeats the known state raises nothing.
/// </summary>
[EventName("integrations.integration-connection-state-changed")]
public sealed record IntegrationConnectionStateChangedDomainEvent(
    Guid AccountId,
    Guid WorkspaceId,
    Guid ConnectionId,
    DateTimeOffset OccurredAt
) : WorkspaceScopedDomainEvent(AccountId, WorkspaceId, OccurredAt);
