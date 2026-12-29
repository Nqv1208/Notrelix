using global::Notrelix.Application.Common.Models;
using DomainRule = Notrelix.Domain.Common.Exceptions.BusinessRuleException;
using Notrelix.Domain.Integrations;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Calendar.DTOs;
using Notrelix.Application.Features.Integrations.Connections;

namespace Notrelix.Application.Features.Integrations.Calendar.Commands.TriggerCalendarSync;

/// <summary>
/// UC-INT-H04 — Sync now. Starts one sync run on the binding and queues it: the handler makes no provider call, it records the run
/// on the binding and writes the intent to the outbox with the same commit. A press while a run is in progress, or while the provider
/// asked to wait, starts nothing and answers with the run that holds the binding. The same Idempotency-Key replays the same answer.
/// Sync now reads the provider, so the binding must pull (Pull or Both) and name a calendar.
/// </summary>
[IdempotencyOperation("integrations.calendar.sync-now.v1")]
public record TriggerCalendarSyncCommand(Guid IntegrationId)
    : ICommand<Result<CalendarSyncRunDto>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IIdempotentRequest
{
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("integrations.calendar-integration"), IntegrationId);
    public PermissionAction Action => PermissionAction.ManageIntegrations;
}

public class TriggerCalendarSyncCommandHandler(
    IIntegrationDbContext context,
    IIntegrationEventCollector events,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock) : IRequestHandler<TriggerCalendarSyncCommand, Result<CalendarSyncRunDto>>
{
    /// <summary>A run that has not settled after this long is taken to have stopped; the next press starts a new one.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

    public async Task<Result<CalendarSyncRunDto>> Handle(TriggerCalendarSyncCommand request, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var integration = await context.CalendarIntegrations
            .FirstOrDefaultAsync(ci => ci.Id == request.IntegrationId && ci.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException(nameof(CalendarIntegration), request.IntegrationId);

        if (!integration.IsActive)
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_NotActive, "The calendar binding is not active.");
        if (integration.SyncDirection == CalendarSyncDirection.Push)
            throw new DomainRule(
                IntegrationRuleCodes.Integrations_Calendar_SyncNeedsPull, "Sync now reads the provider calendar, so the binding must pull.");
        if (string.IsNullOrWhiteSpace(integration.ExternalCalendarId))
            throw new DomainRule(IntegrationRuleCodes.Integrations_Calendar_SyncNeedsCalendar, "Choose a calendar before syncing.");
        var connection = await context.IntegrationConnections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == integration.ConnectionId, cancellationToken)
            ?? throw new NotFoundException(nameof(IntegrationConnection), integration.ConnectionId);
        await IntegrationPermissions.RequireAsync(context, connection, IntegrationPermissions.ReadEvents, cancellationToken);

        var runId = Guid.CreateVersion7();
        if (integration.TryBeginSync(runId, now, StaleAfter))
        {
            events.Add(new CalendarSyncRequestedV1(
                EventId: Guid.CreateVersion7(),
                IntegrationId: integration.Id,
                RunId: runId,
                AccountIdValue: integration.AccountId,
                WorkspaceIdValue: integration.WorkspaceId,
                OccurredAt: now,
                CorrelationId: Guid.CreateVersion7(),
                ActorUserIdValue: requestContext.UserId));
        }

        return Result<CalendarSyncRunDto>.Success(new CalendarSyncRunDto(
            integration.Id, integration.SyncRunId, CalendarIntegrationMapper.StatusOf(integration, now), integration.SyncStartedAt));
    }
}
