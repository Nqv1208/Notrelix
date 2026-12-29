using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Application.Features.Workspaces.Public.Members;

namespace Notrelix.Application.Features.Workspaces.Members.Services;

public sealed class WorkspaceMemberFacts : IWorkspaceMemberFacts
{
    private readonly IWorkspaceDbContext _context;

    public WorkspaceMemberFacts(IWorkspaceDbContext context) => _context = context;

    public async Task<WorkspaceMemberFact?> FindAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken)
    {
        var member = await _context.WorkspaceMembers
            .AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && m.UserId == userId && m.Status != WorkspaceMemberStatus.Removed)
            .Select(m => new { m.Role, m.Status })
            .FirstOrDefaultAsync(cancellationToken);

        return member is null
            ? null
            : new WorkspaceMemberFact(userId, member.Role.ToString(), member.Status == WorkspaceMemberStatus.Active);
    }

    public Task<bool> IsArchivedAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        _context.Workspaces.AsNoTracking().AnyAsync(
            w => w.Id == workspaceId && w.Status == WorkspaceStatus.Archived && w.DeletedAt == null, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListActiveColleagueIdsAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        await _context.WorkspaceMembers
            .AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId)
            .Where(Notrelix.Domain.Workspaces.Rules.WorkspaceMemberRules.ActiveColleague)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListActiveOwnerIdsAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        await _context.WorkspaceMembers
            .AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && m.Status == WorkspaceMemberStatus.Active && m.Role == WorkspaceRole.Owner)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<(Guid WorkspaceId, bool IsOwner)>> ListActiveMembershipsAsync(
        Guid accountId, Guid userId, CancellationToken cancellationToken)
    {
        var rows = await _context.WorkspaceMembers
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(m => m.AccountId == accountId && m.UserId == userId && m.Status == WorkspaceMemberStatus.Active
                && _context.Workspaces.Any(w => w.Id == m.WorkspaceId && w.DeletedAt == null))
            .Select(m => new { m.WorkspaceId, IsOwner = m.Role == WorkspaceRole.Owner })
            .ToListAsync(cancellationToken);
        return rows.Select(m => (m.WorkspaceId, m.IsOwner)).ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListActiveAdministratorIdsAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        await _context.WorkspaceMembers
            .AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && m.Status == WorkspaceMemberStatus.Active
                && (m.Role == WorkspaceRole.Owner || m.Role == WorkspaceRole.Admin))
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken);
}
