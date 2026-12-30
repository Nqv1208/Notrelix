using Notrelix.Application.Features.Workspaces.Public.ApiTokens;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Workspaces.ApiTokens;

public sealed class WorkspaceApiTokenPolicyFactsReader : IWorkspaceApiTokenPolicyFacts
{
    private readonly ApplicationDbContext _context;

    public WorkspaceApiTokenPolicyFactsReader(ApplicationDbContext context) => _context = context;

    public Task<int?> FindMaxLifetimeDaysAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        _context.Workspaces.AsNoTracking()
            .Where(w => w.Id == workspaceId && w.DeletedAt == null)
            .Select(w => w.Settings.ApiTokenMaxLifetimeDays)
            .FirstOrDefaultAsync(cancellationToken);
}
