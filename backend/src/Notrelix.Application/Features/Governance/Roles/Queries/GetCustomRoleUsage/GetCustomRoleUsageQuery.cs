using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Governance.Abstractions;

namespace Notrelix.Application.Features.Governance.Roles.Queries.GetCustomRoleUsage;

/// <summary>A person holding the role in one workspace.</summary>
public sealed record CustomRoleHolderDto(Guid UserId, string? Name);

/// <summary>
/// The holders of the role in one workspace. Only workspaces with a holder are listed; the client names
/// each workspace and adds the empty ones from the Account's workspace list.
/// </summary>
public sealed record CustomRoleWorkspaceUsageDto(Guid WorkspaceId, IReadOnlyList<CustomRoleHolderDto> Holders);

public sealed record CustomRoleUsageDto(Guid RoleId, IReadOnlyList<CustomRoleWorkspaceUsageDto> Workspaces);

/// <summary>Which workspaces of the Account use a custom role, and who holds it in each.</summary>
public sealed record GetCustomRoleUsageQuery(Guid RoleId)
    : IQuery<Result<CustomRoleUsageDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class GetCustomRoleUsageQueryHandler : IRequestHandler<GetCustomRoleUsageQuery, Result<CustomRoleUsageDto>>
{
    private readonly IGovernanceDbContext _context;
    private readonly ICurrentRequestContext _request;
    private readonly IActorLookupService _actors;

    public GetCustomRoleUsageQueryHandler(IGovernanceDbContext context, ICurrentRequestContext request, IActorLookupService actors)
    {
        _context = context;
        _request = request;
        _actors = actors;
    }

    public async Task<Result<CustomRoleUsageDto>> Handle(GetCustomRoleUsageQuery query, CancellationToken cancellationToken)
    {
        var accountId = _request.RequireAccountId();
        var exists = await _context.CustomRoles.AsNoTracking()
            .AnyAsync(r => r.Id == query.RoleId && r.AccountId == accountId, cancellationToken);
        if (!exists)
        {
            throw new NotFoundException("CustomRole", query.RoleId);
        }

        // The account request carries no workspace, so the per-workspace filter is lifted and the account scopes it.
        var rows = await _context.MemberRoleAssignments.AsNoTracking().IgnoreQueryFilters()
            .Where(a => a.AccountId == accountId && a.CustomRoleId == query.RoleId)
            .Select(a => new { a.WorkspaceId, a.MemberId })
            .ToListAsync(cancellationToken);

        var people = rows.Select(r => r.MemberId).Distinct().ToList();
        var names = people.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _actors.FindManyAsync(people, cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);

        var workspaces = rows
            .GroupBy(r => r.WorkspaceId)
            .Select(g => new CustomRoleWorkspaceUsageDto(
                g.Key,
                g.Select(r => new CustomRoleHolderDto(r.MemberId, names.GetValueOrDefault(r.MemberId)))
                    .OrderBy(h => h.Name, StringComparer.CurrentCulture)
                    .ToArray()))
            .OrderByDescending(w => w.Holders.Count)
            .ToArray();
        return Result<CustomRoleUsageDto>.Success(new CustomRoleUsageDto(query.RoleId, workspaces));
    }
}
