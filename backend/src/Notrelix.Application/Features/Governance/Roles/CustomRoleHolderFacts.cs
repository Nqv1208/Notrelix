using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.Public.Roles;

namespace Notrelix.Application.Features.Governance.Roles;

public sealed class CustomRoleHolderFacts(IGovernanceDbContext context) : ICustomRoleHolderFacts
{
    public async Task<IReadOnlyList<CustomRoleHolder>> ListHoldersAsync(Guid workspaceId, string action, CancellationToken cancellationToken)
    {
        return await context.MemberRoleAssignments.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId
                && context.CustomRoles.Any(r => r.Id == a.CustomRoleId && r.Permissions.Any(p => p.Action == action && p.IsAllowed)))
            .Select(a => new CustomRoleHolder(a.MemberId, a.AssignedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListWorkspacesHeldAsync(Guid accountId, Guid userId, string action, CancellationToken cancellationToken)
    {
        return await context.MemberRoleAssignments.AsNoTracking().IgnoreQueryFilters()
            .Where(a => a.AccountId == accountId && a.MemberId == userId
                && context.CustomRoles.Any(r => r.Id == a.CustomRoleId && r.Permissions.Any(p => p.Action == action && p.IsAllowed)))
            .Select(a => a.WorkspaceId)
            .ToListAsync(cancellationToken);
    }
}
