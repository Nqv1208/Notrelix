using System.Buffers.Binary;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing;

/// <summary>
/// Account-wide usage counts for Billing. The counts come from definer functions that return
/// only numbers and only for a workspace the caller holds, because row-level security alone
/// would hide the account's other workspaces from a workspace-level caller.
/// </summary>
public sealed class BillingUsageReader : IBillingUsageReader
{
    private readonly ApplicationDbContext _context;

    public BillingUsageReader(ApplicationDbContext context) => _context = context;

    public async Task<BillingAccountUsage> GetAccountUsageAsync(
        Guid accountId, Guid? workspaceId, CancellationToken cancellationToken)
    {
        var rows = await _context.Database
            .SqlQuery<UsageRow>($"""
                SELECT member_seats, guest_seats, storage_bytes
                FROM ops.billing_account_usage({accountId}, {workspaceId})
                """)
            .ToListAsync(cancellationToken);

        // No row means the caller may not ask. Reading that as "nothing is used" would admit everybody.
        var row = rows.SingleOrDefault()
            ?? throw new InvalidOperationException("The usage of the account was not returned: the caller holds neither the workspace nor the account.");
        return new BillingAccountUsage(row.MemberSeats, row.GuestSeats, row.StorageBytes);
    }

    public async Task<bool> HasSeatAsync(
        Guid accountId, Guid? workspaceId, Guid userId, bool guest, CancellationToken cancellationToken)
    {
        var rows = await _context.Database
            .SqlQuery<bool>($"SELECT ops.billing_has_seat({accountId}, {workspaceId}, {userId}, {guest}) AS \"Value\"")
            .ToListAsync(cancellationToken);
        return rows.SingleOrDefault();
    }

    public async Task LockSeatAdmissionAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "The seat admission lock must be acquired inside the active request transaction.");
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"billing.seat-admission:{accountId:N}"));
        var key = BinaryPrimitives.ReadInt64BigEndian(hash);
        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
    }

    public Task<int> CountWorkspacesAsync(Guid accountId, CancellationToken cancellationToken)
        => _context.Workspaces.AsNoTracking().CountAsync(w => w.AccountId == accountId && w.DeletedAt == null, cancellationToken);

    public Task<bool> IsAccountOwnerAsync(Guid accountId, Guid userId, CancellationToken cancellationToken)
        => _context.AccountMembers.AsNoTracking().AnyAsync(m =>
            m.AccountId == accountId
            && m.UserId == userId
            && m.Role == AccountRole.Owner
            && m.Status == AccountMemberStatus.Active, cancellationToken);

    private sealed class UsageRow
    {
        public int MemberSeats { get; set; }
        public int GuestSeats { get; set; }
        public long StorageBytes { get; set; }
    }
}
