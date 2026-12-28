using global::Notrelix.Application.Common.Models;
using DomainRule = Notrelix.Domain.Common.Exceptions.BusinessRuleException;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Calendar.DTOs;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Application.Features.WorkManagement.Public.CalendarSource;
using Notrelix.Domain.Integrations;

namespace Notrelix.Application.Features.Integrations.Calendar.Commands.PushItemToCalendar;

/// <summary>
/// UC-INT-H07 — writes the Notrelix title and due date of one item to the calendar of a Push or Both binding: the event is made when
/// the item has none (and a link keeps both identities), or changed when it has one. Writing the Notrelix value settles a sync
/// conflict (UC-INT-H06): the provider copy now holds what Notrelix holds. The item is never changed, and a person who cannot see
/// the item's board is told it does not exist. An item with no due date or an archived item is refused. The same Idempotency-Key
/// replays the same answer.
/// </summary>
[IdempotencyOperation("integrations.calendar.push-item.v1")]
public sealed record PushItemToCalendarCommand(Guid WorkspaceId, Guid ItemId, Guid IntegrationId)
    : ICommand<Result<CalendarItemLinkDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class PushItemToCalendarCommandHandler(
    IIntegrationDbContext context,
    IIntegrationSecretStore secrets,
    ICalendarProviderClient provider,
    IWorkItemCalendarFacts items,
    IResourceVisibility visibility,
    ICurrentRequestContext requestContext,
    IAuditService audit,
    IDateTimeProvider clock) : IRequestHandler<PushItemToCalendarCommand, Result<CalendarItemLinkDto>>
{
    private const string ItemKind = "work-management.board-item";

    public async Task<Result<CalendarItemLinkDto>> Handle(PushItemToCalendarCommand request, CancellationToken cancellationToken)
    {
        var actorId = requestContext.UserId;
        var integration = await context.CalendarIntegrations
            .Include(ci => ci.EventLinks)
            .FirstOrDefaultAsync(ci => ci.Id == request.IntegrationId && ci.WorkspaceId == request.WorkspaceId && ci.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException(nameof(CalendarIntegration), request.IntegrationId);
        if (!integration.IsActive)
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_NotActive, "The calendar binding is not active.");
        if (integration.SyncDirection == CalendarSyncDirection.Pull)
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_PushNeedsPush, "Adding to the calendar writes to the provider, so the binding must push.");
        if (string.IsNullOrWhiteSpace(integration.ExternalCalendarId))
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_PushNeedsCalendar, "Choose a calendar before adding an item to it.");

        var facts = await items.FindAsync(request.WorkspaceId, request.ItemId, cancellationToken);
        IReadOnlyList<Guid> seen = facts is null ? [] : await visibility.VisibleBoardIdsAsync(request.WorkspaceId, actorId, cancellationToken);
        if (facts is null || !seen.Contains(facts.BoardId)) throw new NotFoundException(ItemKind, request.ItemId);
        if (facts.IsArchived)
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_ItemArchived, "An archived item is not written to a calendar.");
        if (facts.DueDay is not { } due)
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_ItemNeedsDate, "Give the item a due date before adding it to a calendar.");

        var connection = await IntegrationConnectionLookup.RequireAsync(context, request.WorkspaceId, integration.ConnectionId, cancellationToken);
        if (connection.Status != IntegrationConnectionStatus.Active)
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_ConnectionMustBeActive, "Calendar integration connection must be active.");
        var token = await IntegrationAccessTokens.ReadAsync(context, secrets, connection, cancellationToken)
            ?? throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_ProviderWrite, "The connection has no usable grant; reconnect it.");

        // A link the provider removed makes a new event: the provider keeps the removal, and the item is linked to what is written now.
        var link = integration.EventLinks.SingleOrDefault(l => l.InternalEventId == request.ItemId);
        var existing = link is { ProviderDeletedAt: null } ? link.ExternalEventId : null;
        var written = await provider.PutEventAsync(
            connection.Provider, token, integration.ExternalCalendarId,
            new ProviderEventUpsert(existing, facts.Title, due.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), ItemKind, request.ItemId), cancellationToken);
        if (!written.Succeeded)
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_ProviderWrite, "The provider could not take the item now.");

        var event_ = written.Value!;
        var now = clock.UtcNow;
        integration.RecordEventPushed(request.ItemId, event_.ExternalEventId, event_.ETag);

        // What the provider stored is the held value, so the next read of this event is identical and no conflict is raised.
        var held = CalendarSyncFingerprint.Create(event_.Title, event_.DueDate);
        var row = await context.CalendarEvents
            .FirstOrDefaultAsync(e => e.IntegrationId == integration.Id && e.ExternalEventId == event_.ExternalEventId, cancellationToken);
        if (row is null)
            context.CalendarEvents.Add(CalendarEvent.Create(
                integration.Id, event_.ExternalEventId, ResourceRef.Create(ResourceKind.Create(ItemKind), request.ItemId, request.WorkspaceId), held));
        else row.UpdateSyncHash(held);

        await IntegrationConnectionAudit.RecordAsync(
            audit, request.WorkspaceId, actorId, connection, IntegrationConnectionAudit.CalendarItemPushed, cancellationToken,
            new { itemId = request.ItemId, integrationId = integration.Id, pushedAt = now });

        return Result<CalendarItemLinkDto>.Success(new CalendarItemLinkDto(
            integration.Id, integration.Provider.ToString(), integration.ExternalCalendarId, integration.SyncDirection.ToString(), true, false, null));
    }
}
