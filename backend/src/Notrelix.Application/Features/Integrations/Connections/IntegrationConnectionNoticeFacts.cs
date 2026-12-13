using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Public.Notices;
using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Application.Features.Integrations.Connections;

public sealed class IntegrationConnectionNoticeFacts(IIntegrationDbContext db) : IIntegrationConnectionNoticeFacts
{
    public async Task<IntegrationConnectionNoticeFact?> FindExpiredAsync(
        Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
    {
        var c = await db.IntegrationConnections
            .AsNoTracking()
            .Where(x => x.Id == connectionId && x.WorkspaceId == workspaceId && x.DeletedAt == null
                && x.Status == IntegrationConnectionStatus.Expired)
            .Select(x => new { x.Provider, x.ProviderAccountName, x.CreatedBy })
            .FirstOrDefaultAsync(cancellationToken);
        if (c is null) return null;

        var label = string.IsNullOrWhiteSpace(c.ProviderAccountName) ? c.Provider.ToString() : $"{c.Provider} ({c.ProviderAccountName})";
        return new IntegrationConnectionNoticeFact(label, c.CreatedBy);
    }
}
