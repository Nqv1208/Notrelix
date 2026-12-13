using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Scoping;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Features.Accounts.Accounts.Queries.ListMyAccounts;

/// <summary>One Account the caller is an active member of, with the caller's own role there.</summary>
public sealed record MyAccountDto(Guid Id, string Name, string Slug, string Type, string Status, string MyRole);

/// <summary>One page of the caller's Accounts. <see cref="NextCursor"/> is null on the last page.</summary>
public sealed record MyAccountPageDto(IReadOnlyList<MyAccountDto> Items, string? NextCursor);

/// <summary>
/// The Accounts the caller holds an active membership in, ordered by name, at most 100 a page. The subject is
/// always the signed-in person: only their own memberships are read, so another person's Accounts, and Accounts
/// the caller was removed from, never appear. The request carries no Account, so any signed-in person may ask.
/// An Account that is not Active (suspended or closed) is listed with its status so the client can show it as
/// unavailable. The cursor is the offset of the next row; shortcut: a membership added between two pages can
/// shift a row, fine for a list a person changes a few times a year.
/// </summary>
public sealed record ListMyAccountsQuery(string? Cursor = null, int Limit = ListMyAccountsQuery.DefaultLimit)
    : IQuery<Result<MyAccountPageDto>>, IAuthenticatedRequest, IReadRequest, IGlobalRequest
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 100;
}

public sealed class ListMyAccountsQueryValidator : AbstractValidator<ListMyAccountsQuery>
{
    public ListMyAccountsQueryValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, ListMyAccountsQuery.MaxLimit);
        RuleFor(x => x.Cursor).Must(c => string.IsNullOrEmpty(c) || (int.TryParse(c, out var n) && n >= 0))
            .WithMessage("The cursor is not valid.");
    }
}

public sealed class ListMyAccountsQueryHandler : IRequestHandler<ListMyAccountsQuery, Result<MyAccountPageDto>>
{
    private readonly IAccountDbContext _context;
    private readonly ICurrentRequestContext _requestContext;

    public ListMyAccountsQueryHandler(IAccountDbContext context, ICurrentRequestContext requestContext)
    {
        _context = context;
        _requestContext = requestContext;
    }

    public async Task<Result<MyAccountPageDto>> Handle(ListMyAccountsQuery query, CancellationToken ct)
    {
        var userId = _requestContext.UserId;
        if (userId == Guid.Empty)
            return Result<MyAccountPageDto>.Failure("User is not authenticated");

        var offset = int.TryParse(query.Cursor, out var parsed) ? parsed : 0;
        var rows = await (
            from member in _context.AccountMembers.AsNoTracking()
            join account in _context.Accounts.AsNoTracking() on member.AccountId equals account.Id
            where member.UserId == userId
                && member.Status == AccountMemberStatus.Active
                && account.DeletedAt == null
            orderby account.Name, account.Id
            select new { account.Id, account.Name, account.Slug, account.Type, account.Status, member.Role })
            .Skip(offset).Take(query.Limit + 1)
            .ToListAsync(ct);

        var items = rows.Take(query.Limit)
            .Select(r => new MyAccountDto(r.Id, r.Name, r.Slug, r.Type.ToString(), r.Status.ToString(), r.Role.ToString()))
            .ToList();
        var next = rows.Count > query.Limit
            ? (offset + query.Limit).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : null;
        return Result<MyAccountPageDto>.Success(new MyAccountPageDto(items, next));
    }
}
