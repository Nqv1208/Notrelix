using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Public.ConnectionNames;

namespace Notrelix.Application.Features.Integrations.Connections;

public sealed class WorkspaceConnectionNames(IIntegrationDbContext context) : IWorkspaceConnectionNames
{
    public async Task<IReadOnlyList<string>> ListAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var rows = await context.IntegrationConnections.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && c.DeletedAt == null && c.Status != IntegrationConnectionStatus.Revoked)
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .Select(c => new { c.Provider, c.ProviderAccountName })
            .ToListAsync(cancellationToken);
        return rows.Select(r => r.ProviderAccountName is { Length: > 0 } name ? $"{r.Provider} ({name})" : r.Provider.ToString()).ToList();
    }
}
