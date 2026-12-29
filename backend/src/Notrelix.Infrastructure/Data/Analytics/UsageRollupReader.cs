using Notrelix.Application.Features.Analytics.Abstractions;

namespace Notrelix.Infrastructure.Data.Analytics;

/// <summary>The application login reads the rollup under row-level security; only the consumers' login writes it.</summary>
public sealed class UsageRollupReader(ApplicationDbContext context) : IUsageRollupReader
{
    public async Task<IReadOnlyList<(DateOnly Day, int Added)>> MembersAddedAsync(
        Guid workspaceId, DateOnly from, CancellationToken cancellationToken)
    {
        var rows = await context.Set<WorkspaceUsageDaily>().AsNoTracking()
            .Where(u => u.WorkspaceId == workspaceId && u.UsageDate >= from)
            .Select(u => new { u.UsageDate, u.NewUsers })
            .ToListAsync(cancellationToken);
        return rows.Select(r => (r.UsageDate, r.NewUsers)).ToList();
    }
}
