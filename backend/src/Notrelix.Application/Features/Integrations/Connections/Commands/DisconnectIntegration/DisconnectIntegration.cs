using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;

namespace Notrelix.Application.Features.Integrations.Connections.Commands.DisconnectIntegration;

/// <summary>
/// Disconnects a connection of the workspace: it is revoked (its secrets are revoked after commit by the
/// revoked-connection consumer) and any calendar binding that used it stops syncing.
/// </summary>
public record DisconnectIntegrationCommand(Guid WorkspaceId, Guid ConnectionId)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public class DisconnectIntegrationCommandHandler : IRequestHandler<DisconnectIntegrationCommand, Result>
{
    private readonly IIntegrationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _clock;
    private readonly IAuditService _audit;

    public DisconnectIntegrationCommandHandler(
        IIntegrationDbContext context, ICurrentRequestContext requestContext, IDateTimeProvider clock, IAuditService audit)
    {
        _context = context;
        _requestContext = requestContext;
        _clock = clock;
        _audit = audit;
    }

    public async Task<Result> Handle(DisconnectIntegrationCommand request, CancellationToken cancellationToken)
    {
        // A connection that is already disconnected is found too: repeating the request is a no-op, not a 404.
        var connection = await _context.IntegrationConnections.FirstOrDefaultAsync(c =>
                c.Id == request.ConnectionId && c.WorkspaceId == request.WorkspaceId && c.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException(nameof(IntegrationConnection), request.ConnectionId);
        if (connection.Status == IntegrationConnectionStatus.Revoked) return Result.Success();

        var actorId = _requestContext.UserId;
        var now = _clock.UtcNow;

        var bindings = await _context.CalendarIntegrations
            .Where(ci => ci.ConnectionId == connection.Id && ci.IsActive && ci.DeletedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var binding in bindings) binding.Deactivate(actorId, now);

        connection.Disconnect(actorId, now);
        await IntegrationConnectionAudit.RecordAsync(
            _audit, request.WorkspaceId, actorId, connection, IntegrationConnectionAudit.Disconnected, cancellationToken);
        return Result.Success();
    }
}
