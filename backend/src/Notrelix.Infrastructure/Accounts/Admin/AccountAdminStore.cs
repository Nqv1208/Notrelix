using Notrelix.Application.Features.Accounts.Admin;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;

namespace Notrelix.Infrastructure.Accounts.Admin;

/// <summary>
/// The Account administration writes that no tenant policy covers, each through one owner-defined function of
/// 039_account_membership_entry.sql (or the tracked row where no session context exists). Nothing here widens a policy.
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
            .SqlQuery<DirectoryRow>($"SELECT user_id, name, email FROM ops.account_member_directory({accountId})")
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.UserId, r => (r.Name, r.Email));
    }

    public async Task LockOwnersAsync(Guid accountId, CancellationToken ct) =>
        await _context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM account.accounts WHERE id = {accountId} AND deleted_at IS NULL FOR UPDATE", ct);

    public Task SetMemberGrantAsync(Guid accountId, Guid userId, AccountRole role, string state, DateTimeOffset now, CancellationToken ct) =>
        _grants.SetAccountMemberGrantAsync(accountId, userId, role, state, now, ct);

    public Task StepDownOwnerGrantAsync(Guid accountId, Guid userId, AccountRole role, DateTimeOffset now, CancellationToken ct) =>
        _grants.StepDownAccountOwnerGrantAsync(accountId, userId, role, now, ct);

    public async Task<AcceptedAccountInvitation?> AcceptInvitationAsync(string tokenHash, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var at = now.ToUniversalTime();
        var rows = await _context.Database
            .SqlQuery<AcceptRow>($"SELECT o_outcome AS outcome, o_account_id AS account_id FROM ops.accept_account_invitation({tokenHash}, {userId}, {at})")
            .ToListAsync(ct);
        return rows is [{ AccountId: { } account, Outcome: "accepted" or "already" } row]
            ? new AcceptedAccountInvitation(account, row.Outcome == "already")
            : null;
    }

    /// <summary>
    /// Runs inside a savepoint: a database error rolls back to it and is rethrown, so the surrounding transaction (the
    /// sign-in that called the hook) stays usable. The database function joins only the person the request is signed in
    /// as, so when the sign-in has not bound this user yet the user id (nothing else) is bound for this one call and the
    /// previous value is put back afterwards.
    /// </summary>
    public async Task<int> JoinByVerifiedDomainAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var at = now.ToUniversalTime();
        var transaction = _context.Database.CurrentTransaction;
        const string savepoint = "account_auto_join";
        if (transaction is not null) await transaction.CreateSavepointAsync(savepoint, ct);
        var bound = false;
        string? previous = null;
        try
        {
            previous = (await _context.Database
                .SqlQuery<string>($"SELECT COALESCE(current_setting('app.current_user_id', true), '') AS \"Value\"")
                .ToListAsync(ct)).SingleOrDefault() ?? string.Empty;
            if (!string.Equals(previous, userId.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                var user = userId.ToString();
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_user_id', {user}, true)", ct);
                bound = true;
            }

            var rows = await _context.Database
                .SqlQuery<int>($"SELECT ops.join_account_by_verified_domain({userId}, {at}) AS \"Value\"")
                .ToListAsync(ct);
            if (bound) await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.current_user_id', {previous}, true)", ct);
            if (transaction is not null) await transaction.ReleaseSavepointAsync(savepoint, ct);
            return rows.Count == 1 ? rows[0] : 0;
        }
        catch
        {
            // The rollback to the savepoint also undoes the user binding of this call (set_config is transaction local and rolls back with it).
            if (transaction is not null) await transaction.RollbackToSavepointAsync(savepoint, CancellationToken.None);
            throw;
        }
    }

    public async Task<CreatedAccountOutcome> CreateAccountAsync(
        string name, string slug, string? legalName, DateTimeOffset now, CancellationToken ct)
    {
        var at = now.ToUniversalTime();
        var rows = await _context.Database
            .SqlQuery<CreateRow>($"SELECT o_outcome AS outcome, o_account_id AS account_id FROM ops.create_account({name}, {slug}, {legalName}, {at})")
            .ToListAsync(ct);
        return rows is [{ } row] ? new CreatedAccountOutcome(row.Outcome, row.AccountId) : new CreatedAccountOutcome("denied", null);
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

    private sealed record CreateRow(string Outcome, Guid? AccountId);

    private sealed record AcceptRow(string Outcome, Guid? AccountId);
}
