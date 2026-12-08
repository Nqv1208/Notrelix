using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Infrastructure.Data.Abstractions;

namespace Notrelix.Infrastructure.Integrations.Connections;

/// <summary>
/// Reads the audit rows the backend recorded against one connection. The rows are the platform audit log: the connection is
/// its resource (kind <c>integrations.connection</c>), and the workspace filter keeps another workspace's rows out even if an
/// id were shared. Newest first; the page is keyed on (occurred-at, id).
/// </summary>
public sealed class IntegrationConnectionActivityReader : IIntegrationConnectionActivityReader
{
    internal const string ConnectionResourceKind = "integrations.connection";

    private readonly IAuditDbContext _context;

    public IntegrationConnectionActivityReader(IAuditDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<IntegrationActivityEntryDto>> ReadAsync(
        Guid workspaceId,
        Guid connectionId,
        DateTimeOffset? afterOccurredAt,
        Guid? afterId,
        int take,
        CancellationToken cancellationToken)
    {
        var rows = _context.EnterpriseAuditLogs.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId
                && a.ResourceKind == ConnectionResourceKind
                && a.ResourceId == connectionId);

        if (afterOccurredAt is { } at && afterId is { } id)
        {
            rows = rows.Where(a => a.OccurredAt < at || (a.OccurredAt == at && a.Id.CompareTo(id) < 0));
        }

        return await rows
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Take(take)
            .Select(a => new IntegrationActivityEntryDto(a.Id, a.Action, a.Outcome, a.Severity, a.OccurredAt))
            .ToListAsync(cancellationToken);
    }
}
