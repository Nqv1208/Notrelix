using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;

namespace Notrelix.Infrastructure.Accounts.Admin;

/// <summary>
/// The Account administration writes that no tenant policy covers, each through one owner-defined function of
/// 038_account_membership_entry.sql (or the tracked row where no session context exists). Nothing here widens a policy.
/// </summary>
public sealed class AccountAdminStore : IAccountAdminStore
{
    private readonly ApplicationDbContext _context;
    private readonly AccessGrantProjectionService _grants;

    public AccountAdminStore(ApplicationDbContext context, AccessGrantProjectionService grants)
    {
        _context = context;
        _grants = grants;
    }

    public async Task<IReadOnlyDictionary<Guid, (string Name, string Email)>> MemberDirectoryAsync(Guid accountId, CancellationToken ct)
    {
        var rows = await _context.Database
            .SqlQuery<DirectoryRow>($"SELECT user_id AS \"UserId\", name AS \"Name\", email AS \"Email\" FROM ops.account_member_directory({accountId})")
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.UserId, r => (r.Name, r.Email));
    }

    public async Task LockOwnersAsync(Guid accountId, CancellationToken ct) =>
        await _context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM account.accounts WHERE id = {accountId} AND deleted_at IS NULL FOR UPDATE", ct);

    public Task SetMemberGrantAsync(Guid accountId, Guid userId, AccountRole role, string state, DateTimeOffset now, CancellationToken ct) =>
        _grants.SetAccountMemberGrantAsync(accountId, userId, role, state, now, ct);

    public async Task<AcceptedAccountInvitation?> AcceptInvitationAsync(string tokenHash, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var at = now.ToUniversalTime();
        var rows = await _context.Database
            .SqlQuery<AcceptRow>($"SELECT outcome AS \"Outcome\", account_id AS \"AccountId\" FROM ops.accept_account_invitation({tokenHash}, {userId}, {at})")
            .ToListAsync(ct);
        return rows is [{ AccountId: { } account, Outcome: "accepted" or "already" } row]
            ? new AcceptedAccountInvitation(account, row.Outcome == "already")
            : null;
    }

    /// <summary>
    /// Runs inside a savepoint: a database error rolls back to it and is rethrown, so the surrounding transaction (the
    /// sign-in that called the hook) stays usable.
    /// </summary>
    public async Task<int> JoinByVerifiedDomainAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var at = now.ToUniversalTime();
        var transaction = _context.Database.CurrentTransaction;
        const string savepoint = "account_auto_join";
        if (transaction is not null) await transaction.CreateSavepointAsync(savepoint, ct);
        try
        {
            var rows = await _context.Database
                .SqlQuery<int>($"SELECT ops.join_account_by_verified_domain({userId}, {at}) AS \"Value\"")
                .ToListAsync(ct);
            if (transaction is not null) await transaction.ReleaseSavepointAsync(savepoint, ct);
            return rows.Count == 1 ? rows[0] : 0;
        }
        catch
        {
            if (transaction is not null) await transaction.RollbackToSavepointAsync(savepoint, CancellationToken.None);
            throw;
        }
    }

    public async Task<int> ExpireInvitationsAsync(Guid accountId, DateTimeOffset now, CancellationToken ct)
    {
        if (accountId == Guid.Empty)
            throw new ArgumentException("An invitation sweep acts inside one Account; an empty Account id fails closed.", nameof(accountId));
        var at = now.ToUniversalTime();
        var expired = await _context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE account.account_invitations
               SET status = 'Expired', updated_at = {at}, version = version + 1
             WHERE account_id = {accountId} AND status = 'Pending' AND expires_at <= {at}
            """, ct);
        if (expired > 0)
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
                VALUES (gen_random_uuid(), {accountId}, 'InvitationsExpired', NULL, {expired + " invitation(s) expired"}, {at})
                """, ct);
        return expired;
    }

    private sealed record DirectoryRow(Guid UserId, string Name, string Email);

    private sealed record AcceptRow(string Outcome, Guid? AccountId);
}
