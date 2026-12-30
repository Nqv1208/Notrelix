using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Public.Lifecycle;

namespace Notrelix.Application.Features.Workspaces;

public sealed class AccountWorkspaceFactsProvider : IAccountWorkspaceFacts
{
    private readonly IWorkspaceDbContext _context;

    public AccountWorkspaceFactsProvider(IWorkspaceDbContext context) => _context = context;

    public async Task<IReadOnlyList<AccountWorkspaceFact>> ListAsync(Guid accountId, CancellationToken cancellationToken) =>
        await _context.Workspaces.AsNoTracking()
            .Where(w => w.AccountId == accountId && w.DeletedAt == null)
            .OrderBy(w => w.Name)
            .Select(w => new AccountWorkspaceFact(w.Id, w.Name, w.Slug, w.Status.ToString(), w.CreatedAt))
            .ToListAsync(cancellationToken);
}
