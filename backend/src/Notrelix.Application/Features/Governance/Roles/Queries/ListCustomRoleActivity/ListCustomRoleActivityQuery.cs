using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Governance.Abstractions;

namespace Notrelix.Application.Features.Governance.Roles.Queries.ListCustomRoleActivity;

/// <summary>
/// One change to the Account's custom roles: who did it, which kind (<c>Created</c>, <c>Updated</c>,
/// <c>Archived</c>, <c>Assigned</c>, <c>Removed</c>), the role, the workspace and person an assignment
/// touched, and when. Workspace names are resolved by the client from the Account's workspace list.
/// </summary>
public sealed record CustomRoleActivityEntryDto(
    Guid Id,
    string Kind,
    Guid? ActorUserId,
    string? ActorName,
    Guid RoleId,
    string RoleName,
    Guid? WorkspaceId,
    Guid? SubjectUserId,
    string? SubjectName,
    DateTimeOffset OccurredAt);

/// <summary>A page of activity, newest first; <see cref="HasMore"/> says an older page exists.</summary>
public sealed record CustomRoleActivityPageDto(IReadOnlyList<CustomRoleActivityEntryDto> Items, bool HasMore);

/// <summary>
/// The Account administration trail of custom role changes (first slice), newest first, at most
/// <see cref="MaxLimit"/> rows a page. <see cref="Before"/> is the <c>occurredAt</c> of the last row of the
/// previous page. Readers are the people who manage the Account's roles (Account Owner or Admin).
/// </summary>
public sealed record ListCustomRoleActivityQuery(
    DateTimeOffset? Before = null, int Limit = 20, DateTimeOffset? From = null, DateTimeOffset? To = null)
    : IQuery<Result<CustomRoleActivityPageDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public const int MaxLimit = 50;

    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class ListCustomRoleActivityQueryValidator : AbstractValidator<ListCustomRoleActivityQuery>
{
    public ListCustomRoleActivityQueryValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, ListCustomRoleActivityQuery.MaxLimit);
        RuleFor(x => x.To)
            .GreaterThanOrEqualTo(x => x.From)
            .When(x => x.From is not null && x.To is not null);
    }
}

public sealed class ListCustomRoleActivityQueryHandler
    : IRequestHandler<ListCustomRoleActivityQuery, Result<CustomRoleActivityPageDto>>
{
    private readonly IGovernanceDbContext _context;
    private readonly ICurrentRequestContext _request;
    private readonly IActorLookupService _actors;

    public ListCustomRoleActivityQueryHandler(
        IGovernanceDbContext context, ICurrentRequestContext request, IActorLookupService actors)
    {
        _context = context;
        _request = request;
        _actors = actors;
    }

    public async Task<Result<CustomRoleActivityPageDto>> Handle(
        ListCustomRoleActivityQuery query, CancellationToken cancellationToken)
    {
        var accountId = _request.RequireAccountId();
        var changes = _context.CustomRoleChanges.AsNoTracking().Where(c => c.AccountId == accountId);
        if (query.From is { } from)
            changes = changes.Where(c => c.OccurredAt >= from);
        if (query.To is { } to)
            changes = changes.Where(c => c.OccurredAt <= to);
        if (query.Before is { } before)
            changes = changes.Where(c => c.OccurredAt < before);

        var rows = await changes
            .OrderByDescending(c => c.OccurredAt).ThenByDescending(c => c.Id)
            .Take(query.Limit + 1)
            .ToListAsync(cancellationToken);
        var hasMore = rows.Count > query.Limit;
        if (hasMore)
            rows.RemoveAt(rows.Count - 1);

        var roleIds = rows.Select(r => r.RoleId).Distinct().ToList();
        // An archived role keeps its name in the trail.
        var roleNames = await _context.CustomRoles.AsNoTracking()
            .Where(r => r.AccountId == accountId && roleIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.Name, cancellationToken);

        var people = rows.Select(r => r.ActorUserId).Concat(rows.Select(r => r.SubjectUserId))
            .OfType<Guid>().Distinct().ToList();
        var names = people.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _actors.FindManyAsync(people, cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);

        return Result<CustomRoleActivityPageDto>.Success(new CustomRoleActivityPageDto(
            rows.Select(r => new CustomRoleActivityEntryDto(
                r.Id,
                r.Kind,
                r.ActorUserId,
                r.ActorUserId is { } actor ? names.GetValueOrDefault(actor) : null,
                r.RoleId,
                roleNames.GetValueOrDefault(r.RoleId) ?? string.Empty,
                r.WorkspaceId,
                r.SubjectUserId,
                r.SubjectUserId is { } subject ? names.GetValueOrDefault(subject) : null,
                r.OccurredAt)).ToList(),
            hasMore));
    }
}
