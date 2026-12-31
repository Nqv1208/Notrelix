using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Public.Membership;
using Notrelix.Application.Features.Governance.Public.Roles;
using Notrelix.Application.Features.Workspaces.Public.Members;
using Notrelix.Domain.Accounts.Audit;

namespace Notrelix.Application.Features.Accounts.Audit.Queries.ListAccountAudit;

public sealed record AccountAuditEntryDto(
    Guid Id,
    string Kind,
    Guid? ActorUserId,
    string? ActorName,
    string Summary,
    DateTimeOffset OccurredAt,
    string? ActorSource = null);

public sealed record AccountAuditPageDto(IReadOnlyList<AccountAuditEntryDto> Items, bool HasMore);

/// <summary><see cref="Before"/> is the <c>occurredAt</c> of the previous page's last row.</summary>
public sealed record ListAccountAuditQuery(
    IReadOnlyList<string>? Kinds = null,
    Guid? ActorUserId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    DateTimeOffset? Before = null,
    int Limit = 20)
    : IQuery<Result<AccountAuditPageDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public const int MaxLimit = 50;

    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class ListAccountAuditQueryValidator : AbstractValidator<ListAccountAuditQuery>
{
    public ListAccountAuditQueryValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, ListAccountAuditQuery.MaxLimit);
        RuleFor(x => x.Kinds!)
            .Must(kinds => kinds.Count <= AccountAdminChangeKinds.All.Count && kinds.All(AccountAdminChangeKinds.IsKnown))
            .When(x => x.Kinds is { Count: > 0 })
            .WithMessage("Unknown kind.");
        RuleFor(x => x.To)
            .GreaterThanOrEqualTo(x => x.From)
            .When(x => x.From is not null && x.To is not null);
    }
}

public sealed class ListAccountAuditQueryHandler
    : IRequestHandler<ListAccountAuditQuery, Result<AccountAuditPageDto>>
{
    private readonly IAccountDbContext _context;
    private readonly ICurrentRequestContext _request;
    private readonly IActorLookupService _actors;
    private readonly IWorkspaceMemberFacts _members;
    private readonly ICustomRoleHolderFacts _roleHolders;
    private readonly IAccountMembershipFacts _accounts;

    public ListAccountAuditQueryHandler(
        IAccountDbContext context, ICurrentRequestContext request, IActorLookupService actors,
        IWorkspaceMemberFacts members, ICustomRoleHolderFacts roleHolders, IAccountMembershipFacts accounts)
    {
        _accounts = accounts;
        _members = members;
        _roleHolders = roleHolders;
        _context = context;
        _request = request;
        _actors = actors;
    }

    public async Task<Result<AccountAuditPageDto>> Handle(
        ListAccountAuditQuery query, CancellationToken cancellationToken)
    {
        var accountId = _request.RequireAccountId();
        var changes = _context.AccountAdminChanges.AsNoTracking().Where(c => c.AccountId == accountId);
        // Left out before paging, so neither the page nor its cursor shows that there was anything else.
        if (!await HoldsViewBillingAsync(accountId, cancellationToken))
            changes = changes.Where(c => !AccountAdminChangeKinds.Billing.Contains(c.Kind));
        if (query.Kinds is { Count: > 0 } kinds)
            changes = changes.Where(c => kinds.Contains(c.Kind));
        if (query.ActorUserId is { } actorId)
            changes = changes.Where(c => c.ActorUserId == actorId);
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

        var people = rows.Select(r => r.ActorUserId).OfType<Guid>().Distinct().ToList();
        var names = people.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _actors.FindManyAsync(people, cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);

        return Result<AccountAuditPageDto>.Success(new AccountAuditPageDto(
            rows.Select(r => new AccountAuditEntryDto(
                r.Id,
                r.Kind,
                r.ActorUserId,
                r.ActorUserId is { } actor ? names.GetValueOrDefault(actor) : null,
                r.Summary,
                r.OccurredAt,
                r.ActorSource)).ToList(),
            hasMore));
    }

    /// <summary>ViewBilling: an active account Owner, or an active member of a workspace whose custom role adds it there.</summary>
    private async Task<bool> HoldsViewBillingAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (await _accounts.IsActiveOwnerAsync(accountId, _request.UserId, cancellationToken))
            return true;

        var held = await _roleHolders.ListWorkspacesHeldAsync(accountId, _request.UserId, nameof(PermissionAction.ViewBilling), cancellationToken);
        if (held.Count == 0)
            return false;

        var memberships = await _members.ListActiveMembershipsAsync(accountId, _request.UserId, cancellationToken);
        return memberships.Any(m => held.Contains(m.WorkspaceId));
    }
}
