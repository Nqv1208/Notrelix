using global::Notrelix.Application.Common.Models;
using DomainRule = Notrelix.Domain.Common.Exceptions.BusinessRuleException;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Rules;

namespace Notrelix.Application.Features.Integrations.Calendar.Commands.ConnectCalendar;

/// <summary>
/// UC-INT-H01 — binds a provider calendar to an Active OAuth connection of the workspace. The binding points at the connection, so
/// the access token stays behind the connection's secret reference: the request carries no token and this handler never reads one.
/// A second active binding for the same provider on another still-active connection is refused; repeating the request for the same
/// connection returns the same binding (applying the calendar and direction asked for). A stale binding (its connection was
/// revoked) is replaced.
/// </summary>
[IdempotencyOperation("integrations.calendar.bind.v1")]
public record ConnectCalendarCommand(
    Guid WorkspaceId,
    Guid ConnectionId,
    string ExternalCalendarId,
    string SyncDirection
) : ICommand<Result<Guid>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public class ConnectCalendarCommandHandler : IRequestHandler<ConnectCalendarCommand, Result<Guid>>
{
    public const string CalendarAlreadyBound = IntegrationRuleCodes.Integrations_Calendar_AlreadyBound;

    private readonly IIntegrationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditService _audit;

    public ConnectCalendarCommandHandler(
        IIntegrationDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider clock,
        IAuditService audit)
    {
        _context = context;
        _requestContext = requestContext;
        _clock = clock;
        _audit = audit;
    }

    public async Task<Result<Guid>> Handle(ConnectCalendarCommand request, CancellationToken cancellationToken)
    {
        var syncDirection = Enum.Parse<CalendarSyncDirection>(request.SyncDirection, ignoreCase: true);
        var now = _clock.UtcNow;
        var workspaceId = request.WorkspaceId;
        var actorId = _requestContext.UserId;

        var connection = await IntegrationConnectionLookup.RequireAsync(_context, workspaceId, request.ConnectionId, cancellationToken);
        var calendarProvider = connection.Provider switch
        {
            IntegrationProvider.Google => CalendarProvider.Google,
            IntegrationProvider.Microsoft => CalendarProvider.Outlook,
            _ => throw new DomainRule(
                IntegrationRuleCodes.Integrations_Calendar_ConnectionMustBeActive,
                $"Provider '{connection.Provider}' is not a calendar provider."),
        };
        CalendarSyncRules.EnsureConnectionActive(connection.Status == IntegrationConnectionStatus.Active);
        await IntegrationPermissions.RequireAsync(_context, connection, IntegrationPermissions.ReadEvents, cancellationToken);

        var calendarId = request.ExternalCalendarId.Trim();
        var existing = await _context.CalendarIntegrations
            .FirstOrDefaultAsync(ci =>
                ci.WorkspaceId == workspaceId
                && ci.Provider == calendarProvider
                && ci.DeletedAt == null, cancellationToken);

        CalendarIntegration binding;
        if (existing is not null && existing.ConnectionId == connection.Id)
        {
            binding = existing;
            binding.Activate(actorId, now);
            if (binding.SyncDirection != syncDirection) binding.ChangeSyncDirection(syncDirection, actorId, now);
            if (binding.ExternalCalendarId != calendarId)
            {
                binding.ChangeCalendar(calendarId, actorId, now);
                await ResetReadPositionAsync(connection.Id, binding.Id, cancellationToken);
            }
        }
        else
        {
            if (existing is not null)
            {
                var holder = await _context.IntegrationConnections.AsNoTracking().AnyAsync(c =>
                    c.Id == existing.ConnectionId
                    && c.DeletedAt == null
                    && c.Status == IntegrationConnectionStatus.Active, cancellationToken);
                if (existing.IsActive && holder)
                    throw new DomainRule(CalendarAlreadyBound, "This workspace already has a calendar bound for this provider.");

                // Stale: its connection was revoked. The new binding takes over; the old one stays as history.
                existing.Delete(actorId, now);
            }

            binding = CalendarIntegration.Create(
                connection.AccountId, workspaceId, connection.Id, GenerateWebhookPath(), calendarProvider, syncDirection, actorId, now, calendarId);
            _context.CalendarIntegrations.Add(binding);
        }

        await IntegrationConnectionAudit.RecordAsync(
            _audit, workspaceId, actorId, connection, IntegrationConnectionAudit.CalendarLinked, cancellationToken,
            new { calendar = calendarProvider.ToString(), direction = syncDirection.ToString() });

        return Result<Guid>.Success(binding.Id);
    }

    /// <summary>A different calendar starts a new read: the old position belongs to the old calendar.</summary>
    private async Task ResetReadPositionAsync(Guid connectionId, Guid integrationId, CancellationToken cancellationToken)
    {
        var kind = Processing.CalendarSyncUseCase.CursorKind(integrationId);
        var cursors = await _context.IntegrationSyncCursors
            .Where(c => c.ConnectionId == connectionId && c.ResourceKind == kind)
            .ToListAsync(cancellationToken);
        _context.IntegrationSyncCursors.RemoveRange(cursors);
    }

    private static string GenerateWebhookPath()
    {
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
