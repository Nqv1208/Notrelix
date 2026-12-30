using Notrelix.Application.Events.Integrations;
using Notrelix.Domain.Integrations.Connections.Events;

namespace Notrelix.Application.EventMappers.Integrations;

/// <summary>Maps "a connection's grant ended" to its outward contract; Collaboration tells the admins.</summary>
public sealed class IntegrationConnectionExpiredEventMapper
    : IntegrationEventMapperBase<IntegrationConnectionExpiredDomainEvent, IntegrationConnectionExpiredIntegrationEvent>
{
    public override IntegrationConnectionExpiredIntegrationEvent Map(IntegrationConnectionExpiredDomainEvent domainEvent) =>
        new(
            EventId: Guid.CreateVersion7(),
            AccountId: domainEvent.AccountId,
            WorkspaceId: domainEvent.WorkspaceId,
            ConnectionId: domainEvent.ConnectionId,
            CorrelationId: domainEvent.EventId,
            ActorUserId: domainEvent.ExpiredBy,
            OccurredAt: domainEvent.OccurredAt);
}
