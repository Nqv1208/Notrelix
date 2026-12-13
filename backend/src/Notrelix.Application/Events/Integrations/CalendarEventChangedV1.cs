namespace Notrelix.Application.Events.Integrations;

/// <summary>
/// A product-neutral fact: the calendar event mapped to one item changed or was removed at the provider (UC-INT-H03). It names the
/// item by kind and id, never a provider type, token or attendee. `Change` is "changed" or "deleted"; `Title` and `DueDate` are
/// plain text and a date and are absent for a deletion. Integrations never writes Work Management data: a consumer of this fact
/// decides what to do with it. `ActorUserId` is the person who connected the calendar, the one a change made for the binding is attributed to. The event id is derived from the event and its content, so the same change is published once.
/// </summary>
[IntegrationEventTenantScope(IntegrationEventTenantScope.Workspace)]
[EventName("integrations.calendar-event-changed", Version = 1)]
public sealed record CalendarEventChangedV1(
    Guid EventId,
    Guid IntegrationId,
    string ExternalEventId,
    string ItemKind,
    Guid ItemId,
    string Change,
    string? Title,
    DateTime? DueDate,
    Guid AccountIdValue,
    Guid WorkspaceIdValue,
    DateTimeOffset OccurredAt,
    Guid CorrelationId,
    Guid? SourceEventId = null,
    Guid? CausationId = null,
    Guid? ActorUserId = null)
    : IntegrationEvent(
        EventId,
        "integrations.calendar-event-changed",
        1,
        CorrelationId,
        SourceEventId,
        AccountIdValue,
        WorkspaceIdValue,
        actorUserId: ActorUserId,
        causationId: CausationId,
        occurredAt: OccurredAt);
