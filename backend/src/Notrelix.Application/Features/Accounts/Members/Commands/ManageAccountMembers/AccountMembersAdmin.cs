using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Audit;
using Notrelix.Domain.Accounts.Audit;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Features.Accounts.Admin;

public sealed record AccountMemberDto(
    Guid Id, Guid UserId, string Name, string Email, string Role, string Status, long Version, bool IsMe);

/// <summary>One page of the Account's people, with the number of rows the filters match.</summary>
public sealed record AccountMemberPageDto(IReadOnlyList<AccountMemberDto> Items, string? NextCursor, int Total);

/// <summary>
/// The Account's people with their role and standing (Owner and Admin only: it carries emails), 50 rows a page
/// (at most 100), filtered by search text (name or email), role and status. Removed people are left out. The cursor
/// is the offset of the next row; shortcut: a person added between two pages can shift a row, fine for a directory.
/// </summary>
public sealed record ListAccountMembersQuery(string? Search = null, string? Role = null, string? Status = null, string? Cursor = null, int Limit = ListAccountMembersQuery.DefaultLimit)
    : IQuery<Result<AccountMemberPageDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 100;

    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class ListAccountMembersQueryValidator : AbstractValidator<ListAccountMembersQuery>
{
    public ListAccountMembersQueryValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, ListAccountMembersQuery.MaxLimit);
        RuleFor(x => x.Search).MaximumLength(100);
        RuleFor(x => x.Role).Must(r => string.IsNullOrEmpty(r) || Enum.TryParse<AccountRole>(r, out _)).WithMessage("The role is not an Account role.");
        RuleFor(x => x.Status).Must(s => string.IsNullOrEmpty(s) || s is nameof(AccountMemberStatus.Active) or nameof(AccountMemberStatus.Suspended))
            .WithMessage("The status is Active or Suspended.");
        RuleFor(x => x.Cursor).Must(c => string.IsNullOrEmpty(c) || (int.TryParse(c, out var n) && n >= 0)).WithMessage("The cursor is not valid.");
    }
}

public sealed class ListAccountMembersQueryHandler : IRequestHandler<ListAccountMembersQuery, Result<AccountMemberPageDto>>
{
    private readonly IAccountDbContext _context;
    private readonly IAccountAdminStore _store;
    private readonly ICurrentRequestContext _request;

    public ListAccountMembersQueryHandler(IAccountDbContext context, IAccountAdminStore store, ICurrentRequestContext request)
    {
        _context = context;
        _store = store;
        _request = request;
    }

    public async Task<Result<AccountMemberPageDto>> Handle(ListAccountMembersQuery query, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var members = await _context.AccountMembers.AsNoTracking()
            .Where(m => m.AccountId == accountId && m.DeletedAt == null && m.Status != AccountMemberStatus.Removed)
            .ToListAsync(ct);
        var people = await _store.MemberDirectoryAsync(accountId, ct);
        var search = query.Search?.Trim();
        var rows = members
            .Where(m => string.IsNullOrEmpty(query.Role) || m.Role.ToString() == query.Role)
            .Where(m => string.IsNullOrEmpty(query.Status) || m.Status.ToString() == query.Status)
            .Select(m =>
            {
                people.TryGetValue(m.UserId, out var person);
                return new AccountMemberDto(
                    m.Id, m.UserId, person.Name ?? string.Empty, person.Email ?? string.Empty,
                    m.Role.ToString(), m.Status.ToString(), m.Version, m.UserId == _request.UserId);
            })
            .Where(m => string.IsNullOrEmpty(search)
                || m.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || m.Email.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.Role == nameof(AccountRole.Owner) ? 0 : 1)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.Id)
            .ToList();

        var offset = int.TryParse(query.Cursor, out var parsed) ? parsed : 0;
        var page = rows.Skip(offset).Take(query.Limit).ToList();
        var next = offset + page.Count < rows.Count ? (offset + page.Count).ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        return Result<AccountMemberPageDto>.Success(new AccountMemberPageDto(page, next, rows.Count));
    }
}

/// <summary>Owner: any role. Admin: Member, BillingAdmin and SecurityAdmin only. The Account always keeps an Owner.</summary>
public sealed record ChangeAccountMemberRoleCommand(Guid MemberId, string Role, long ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class ChangeAccountMemberRoleCommandHandler : IRequestHandler<ChangeAccountMemberRoleCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly IAccountAdminStore _store;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public ChangeAccountMemberRoleCommandHandler(
        IAccountDbContext context, IAccountAdminStore store, AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _store = store;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result> Handle(ChangeAccountMemberRoleCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        var newRole = AccountAdminSupport.ParseRole(request.Role);
        await _store.LockOwnersAsync(accountId, ct);

        var members = await _context.AccountMembers
            .Where(m => m.AccountId == accountId && m.DeletedAt == null).ToListAsync(ct);
        var actor = members.FirstOrDefault(m => m.UserId == _request.UserId && m.Status == AccountMemberStatus.Active)
            ?? throw new NotFoundException("Member", _request.UserId);
        var target = members.FirstOrDefault(m => m.Id == request.MemberId)
            ?? throw new NotFoundException("Member", request.MemberId);

        AccountAdminSupport.RequireRoleAuthority(actor.Role, target.Role, newRole);
        AccountAdminSupport.RequireVersion(target.Version, request.ExpectedVersion);

        var owners = members.Count(m => m.Role == AccountRole.Owner && m.Status == AccountMemberStatus.Active);
        var before = target.Role;
        var now = _clock.UtcNow;
        target.ChangeRole(newRole, _request.UserId, owners, now);
        if (target.Role != before)
        {
            await _store.SetMemberGrantAsync(accountId, target.UserId, newRole, "Active", now, ct);
            _changes.Record(accountId, AccountAdminChangeKinds.MemberRoleChanged, $"Member {target.UserId}: {before} → {target.Role}");
        }
        return Result.Success();
    }
}

public enum AccountMemberAction { Suspend, Reactivate, Remove }

/// <summary>Suspend, reactivate or remove a member. Admin cannot act on an Owner or an Admin; the last Owner can be neither suspended nor removed.</summary>
public sealed record SetAccountMemberStatusCommand(Guid MemberId, AccountMemberAction Action, long ExpectedVersion)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IAccountRequest, IRequirePermission
{
    PermissionAction IRequirePermission.Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class SetAccountMemberStatusCommandHandler : IRequestHandler<SetAccountMemberStatusCommand, Result>
{
    private readonly IAccountDbContext _context;
    private readonly IAccountAdminStore _store;
    private readonly AccountAdminChangeLog _changes;
    private readonly ICurrentRequestContext _request;
    private readonly IDateTimeProvider _clock;

    public SetAccountMemberStatusCommandHandler(
        IAccountDbContext context, IAccountAdminStore store, AccountAdminChangeLog changes, ICurrentRequestContext request, IDateTimeProvider clock)
    {
        _context = context;
        _store = store;
        _changes = changes;
        _request = request;
        _clock = clock;
    }

    public async Task<Result> Handle(SetAccountMemberStatusCommand request, CancellationToken ct)
    {
        var accountId = _request.RequireAccountId();
        await _store.LockOwnersAsync(accountId, ct);

        var members = await _context.AccountMembers
            .Where(m => m.AccountId == accountId && m.DeletedAt == null).ToListAsync(ct);
        var actor = members.FirstOrDefault(m => m.UserId == _request.UserId && m.Status == AccountMemberStatus.Active)
            ?? throw new NotFoundException("Member", _request.UserId);
        var target = members.FirstOrDefault(m => m.Id == request.MemberId)
            ?? throw new NotFoundException("Member", request.MemberId);

        AccountAdminSupport.RequireRoleAuthority(actor.Role, target.Role);
        AccountAdminSupport.RequireVersion(target.Version, request.ExpectedVersion);

        var owners = members.Count(m => m.Role == AccountRole.Owner && m.Status == AccountMemberStatus.Active);
        var now = _clock.UtcNow;
        var userId = _request.UserId;
        var before = target.Version;
        switch (request.Action)
        {
            case AccountMemberAction.Suspend:
                target.Suspend(userId, now, owners);
                if (target.Version != before)
                {
                    await _store.SetMemberGrantAsync(accountId, target.UserId, target.Role, "Suspended", now, ct);
                    _changes.Record(accountId, AccountAdminChangeKinds.MemberSuspended, $"Member {target.UserId} ({target.Role}) suspended");
                }
                break;
            case AccountMemberAction.Reactivate:
                target.Activate(userId, now);
                if (target.Version != before)
                {
                    await _store.SetMemberGrantAsync(accountId, target.UserId, target.Role, "Active", now, ct);
                    _changes.Record(accountId, AccountAdminChangeKinds.MemberReactivated, $"Member {target.UserId} ({target.Role}) reactivated");
                }
                break;
            default:
                target.Remove(owners, userId, now);
                if (target.Version != before)
                {
                    await _store.SetMemberGrantAsync(accountId, target.UserId, target.Role, "Removed", now, ct);
                    _changes.Record(accountId, AccountAdminChangeKinds.MemberRemoved, $"Member {target.UserId} ({target.Role}) removed");
                }
                break;
        }
        return Result.Success();
    }
}
