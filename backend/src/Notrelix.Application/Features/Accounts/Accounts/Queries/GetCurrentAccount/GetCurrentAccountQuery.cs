using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Features.Accounts.Accounts.Queries.GetCurrentAccount;

/// <summary>
/// The caller's current Account (UC-ACC-B01): its identity, lifecycle status, default region, the caller's
/// Account role, the version a rename quotes as <c>expectedVersion</c>, and how many active people it holds
/// (its workspaces are listed by <c>Workspaces.Workspaces.GetAccountWorkspaces</c>). <see cref="MyRole"/> is null for a person who reaches the Account only through a workspace.
/// </summary>
public sealed record CurrentAccountDto(
    Guid Id,
    string Name,
    string Slug,
    string? LegalName,
    string Type,
    string Status,
    string? DefaultRegionCode,
    string? MyRole,
    long Version,
    int People);

/// <summary>Any member of the Account may read it; the server stays the authority on what each role may change.</summary>
public sealed record GetCurrentAccountQuery
    : IQuery<Result<CurrentAccountDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewWorkspace;
    public ResourceRef? Resource => null;
}

public sealed class GetCurrentAccountQueryHandler : IRequestHandler<GetCurrentAccountQuery, Result<CurrentAccountDto>>
{
    private readonly IAccountDbContext _context;
    private readonly ICurrentRequestContext _requestContext;

    public GetCurrentAccountQueryHandler(
        IAccountDbContext context, ICurrentRequestContext requestContext)
    {
        _context = context;
        _requestContext = requestContext;
    }

    public async Task<Result<CurrentAccountDto>> Handle(GetCurrentAccountQuery request, CancellationToken cancellationToken)
    {
        var accountId = _requestContext.RequireAccountId();
        var account = await _context.Accounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == accountId && a.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException(nameof(Account), accountId);

        var userId = _requestContext.UserId;
        var role = await _context.AccountMembers.AsNoTracking()
            .Where(m => m.AccountId == accountId && m.UserId == userId && m.Status == AccountMemberStatus.Active)
            .Select(m => (AccountRole?)m.Role)
            .FirstOrDefaultAsync(cancellationToken);

        var people = await _context.AccountMembers.AsNoTracking()
            .CountAsync(m => m.AccountId == accountId && m.Status == AccountMemberStatus.Active, cancellationToken);
        return Result<CurrentAccountDto>.Success(new CurrentAccountDto(
            account.Id,
            account.Name,
            account.Slug,
            account.LegalName,
            account.Type.ToString(),
            account.Status.ToString(),
            account.DefaultRegionCode,
            role?.ToString(),
            account.Version,
            people));
    }
}
