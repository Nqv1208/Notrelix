using Notrelix.Application.Features.Integrations.Abstractions;

namespace Notrelix.Application.Features.Integrations.Connections;

public static class IntegrationConnectionLookup
{
    public static async Task<IntegrationConnection> RequireAsync(
        IIntegrationDbContext context, Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
        => await context.IntegrationConnections.FirstOrDefaultAsync(c =>
                c.Id == connectionId
                && c.WorkspaceId == workspaceId
                && c.DeletedAt == null
                && c.Status != IntegrationConnectionStatus.Revoked, cancellationToken)
            ?? throw new NotFoundException(nameof(IntegrationConnection), connectionId);

    /// <summary>
    /// The history owner check: any connection of the workspace, including a disconnected one, because its audit rows
    /// outlive the connection. A connection of another workspace, or an id that does not exist, is NotFound.
    /// </summary>
    public static async Task RequireHistoryAsync(
        IIntegrationDbContext context, Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
    {
        var exists = await context.IntegrationConnections.AsNoTracking().AnyAsync(c =>
            c.Id == connectionId && c.WorkspaceId == workspaceId && c.DeletedAt == null, cancellationToken);
        if (!exists) throw new NotFoundException(nameof(IntegrationConnection), connectionId);
    }
}
