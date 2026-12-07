using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Public.ConnectionUsage;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections.Queries.GetConnectionUsedBy;

namespace Notrelix.Application.Features.Integrations.Connections.Queries.GetIntegrationDisconnectImpact;

/// <summary>
/// What a disconnect would change, read before the member confirms it (UC-INT-B05). What stops: the enabled rules that use
/// the connection, the boards they sit on, their queued runs, and the outgoing deliveries still pending or retrying. What
/// stays: the calendar links the connection created (they are kept as plain links after a disconnect, INT-017). Rules lists
/// every rule that references the connection, enabled or not, so the dialog can name them.
/// </summary>
public sealed record IntegrationDisconnectImpactDto(
    int RulesThatStop,
    int BoardsAffected,
    int QueuedRunsThatStop,
    int HeldDeliveries,
    int LinksThatStay,
    IReadOnlyList<ConnectionRuleUsageDto> Rules);

public sealed record GetIntegrationDisconnectImpactQuery(Guid WorkspaceId, Guid ConnectionId)
    : IQuery<Result<IntegrationDisconnectImpactDto>>, IReadRequest, IWorkspaceRequest, IAuthenticatedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class GetIntegrationDisconnectImpactQueryHandler
    : IRequestHandler<GetIntegrationDisconnectImpactQuery, Result<IntegrationDisconnectImpactDto>>
{
    private static readonly OutboundDeliveryStatus[] HeldStatuses = [OutboundDeliveryStatus.Pending, OutboundDeliveryStatus.Retrying];

    private readonly IIntegrationDbContext _context;
    private readonly IAutomationConnectionUsage _usage;

    public GetIntegrationDisconnectImpactQueryHandler(IIntegrationDbContext context, IAutomationConnectionUsage usage)
    {
        _context = context;
        _usage = usage;
    }

    public async Task<Result<IntegrationDisconnectImpactDto>> Handle(GetIntegrationDisconnectImpactQuery request, CancellationToken ct)
    {
        var connection = await IntegrationConnectionLookup.RequireAsync(_context, request.WorkspaceId, request.ConnectionId, ct);

        var rules = await _usage.ListRulesUsingAsync(request.WorkspaceId, request.ConnectionId, ct);
        var stopping = rules.Where(r => r.IsEnabled).ToList();

        var held = await _context.OutboundDeliveryLog.AsNoTracking().CountAsync(d =>
            d.WorkspaceId == request.WorkspaceId && d.ConnectionId == connection.Id && HeldStatuses.Contains(d.Status), ct);

        var calendarIds = await _context.CalendarIntegrations.AsNoTracking()
            .Where(ci => ci.ConnectionId == connection.Id)
            .Select(ci => ci.Id)
            .ToListAsync(ct);
        var links = calendarIds.Count == 0
            ? 0
            : await _context.CalendarEventLinks.AsNoTracking().CountAsync(l => calendarIds.Contains(l.IntegrationId), ct);

        return Result<IntegrationDisconnectImpactDto>.Success(new IntegrationDisconnectImpactDto(
            RulesThatStop: stopping.Count,
            BoardsAffected: stopping.Where(r => r.BoardId is not null).Select(r => r.BoardId).Distinct().Count(),
            QueuedRunsThatStop: stopping.Sum(r => r.QueuedRuns),
            HeldDeliveries: held,
            LinksThatStay: links,
            Rules: rules.Select(ConnectionRuleUsageDto.From).ToList()));
    }
}
