using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Accounts.Public.Membership;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Members;

namespace Notrelix.Application.Features.Accounts.Members;

/// <summary>
/// Producer-owned implementation of the Accounts public membership admission
/// surface. Maps account lifecycle state into admission semantics inside
/// Application, where that business policy belongs.
/// </summary>
public sealed class AccountMembershipFactsProvider : IAccountMembershipFacts
{
    private readonly IAccountDbContext _context;

    public AccountMembershipFactsProvider(IAccountDbContext context)
    {
        _context = context;
    }

    public async Task<AccountMembershipAdmissionFact?> GetAdmissionAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var status = await _context.Accounts
            .AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(a => (AccountStatus?)a.Status)
            .FirstOrDefaultAsync(cancellationToken);

        if (status is null)
            return null;

        var canAdmitMember = status is AccountStatus.Active or AccountStatus.Trialing;

        return new AccountMembershipAdmissionFact(canAdmitMember);
    }

    public Task<bool> IsActiveMemberAsync(
        Guid accountId,
        Guid userId,
        CancellationToken cancellationToken) =>
        _context.AccountMembers
            .AsNoTracking()
            .AnyAsync(
                m => m.AccountId == accountId && m.UserId == userId && m.Status == AccountMemberStatus.Active,
                cancellationToken);

    public Task<bool> IsActiveOwnerAsync(
        Guid accountId,
        Guid userId,
        CancellationToken cancellationToken) =>
        _context.AccountMembers
            .AsNoTracking()
            .AnyAsync(
                m => m.AccountId == accountId && m.UserId == userId && m.Status == AccountMemberStatus.Active
                    && m.Role == AccountRole.Owner && m.DeletedAt == null,
                cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListActiveOwnerIdsAsync(Guid accountId, CancellationToken cancellationToken) =>
        await _context.AccountMembers
            .AsNoTracking()
            .Where(m => m.AccountId == accountId && m.Status == AccountMemberStatus.Active
                && m.Role == AccountRole.Owner && m.DeletedAt == null)
            .Select(m => m.UserId)
            .ToListAsync(cancellationToken);
}
