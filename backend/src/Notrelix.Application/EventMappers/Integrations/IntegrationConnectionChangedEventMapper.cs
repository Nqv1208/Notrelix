using Notrelix.Application.Events.Integrations;
using Notrelix.Domain.Integrations.Calendar.Events;
using Notrelix.Domain.Integrations.Connections.Events;

namespace Notrelix.Application.EventMappers.Integrations;

/// <summary>
/// Maps every fact that changes what the Integrations page shows to <c>integrations.integration-connection-changed</c>. A
/// rotated secret is left out: a token renewal changes nothing on the page.
/// </summary>
public sealed class IntegrationConnectionChangedEventMapper : IIntegrationEventMapper
{
    public IReadOnlyList<IntegrationEventMapping> Map(IDomainEvent domainEvent)
    {
        if (domainEvent is not WorkspaceScopedDomainEvent fact
            || fact is not (IntegrationConnectionCreatedDomainEvent
                or IntegrationConnectionReauthorizedDomainEvent
                or IntegrationConnectionStateChangedDomainEvent
                or IntegrationConnectionErrorRecordedDomainEvent
                or IntegrationConnectionExpiredDomainEvent
                or IntegrationConnectionRevokedDomainEvent
                or IntegrationConnectionDeletedDomainEvent
                or IntegrationConnectionRestoredDomainEvent
                or IntegrationScopeAddedDomainEvent
                or IntegrationScopeRemovedDomainEvent
                or CalendarIntegrationConnectedDomainEvent
                or CalendarIntegrationActivatedDomainEvent
                or CalendarIntegrationDeactivatedDomainEvent
                or CalendarIntegrationSyncDirectionChangedDomainEvent
                or CalendarSyncStateChangedDomainEvent
                or CalendarSyncedDomainEvent
                or CalendarConflictDetectedDomainEvent))
            return [];

        return
        [
            new IntegrationEventMapping(new IntegrationConnectionChangedV1(
                EventId: Guid.CreateVersion7(),
                AccountId: fact.AccountId,
                WorkspaceId: fact.WorkspaceId,
                CorrelationId: fact.EventId,
                OccurredAt: fact.OccurredAt)),
        ];
    }
}
