using System.Buffers.Binary;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Integrations.Connections;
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

        var row = rows.SingleOrDefault() ?? throw NotReturned();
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

    public Task LockSeatAdmissionAsync(Guid accountId, CancellationToken cancellationToken) =>
        LockAdmissionAsync("seat", accountId, cancellationToken);

    public Task LockStorageAdmissionAsync(Guid accountId, CancellationToken cancellationToken) =>
        LockAdmissionAsync("storage", accountId, cancellationToken);

    public async Task<long> GetStorageBytesAsync(Guid accountId, Guid? workspaceId, CancellationToken cancellationToken)
    {
        var rows = await _context.Database
            .SqlQuery<long?>($"SELECT ops.billing_storage_used({accountId}, {workspaceId}) AS \"Value\"")
            .ToListAsync(cancellationToken);
        return rows.SingleOrDefault() ?? throw NotReturned();
    }

    public async Task<decimal> GetCapacityUsedAsync(
        Guid accountId, Guid? workspaceId, string capabilityCode, CancellationToken cancellationToken)
    {
        var rows = await _context.Database
            .SqlQuery<decimal?>($"SELECT ops.billing_capacity_used({accountId}, {workspaceId}, {capabilityCode}) AS \"Value\"")
            .ToListAsync(cancellationToken);
        return rows.SingleOrDefault() ?? throw NotReturned();
    }

    public Task LockCapacityAdmissionAsync(Guid accountId, CancellationToken cancellationToken) =>
        LockAdmissionAsync("capacity", accountId, cancellationToken);

    // No answer means the caller may not ask. Reading that as "nothing is used" would admit everything.
    private static InvalidOperationException NotReturned() =>
        new("The usage of the account was not returned: the caller holds neither the workspace nor the account.");

    private async Task LockAdmissionAsync(string kind, Guid accountId, CancellationToken cancellationToken)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                $"The {kind} admission lock must be acquired inside the active request transaction.");
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"billing.{kind}-admission:{accountId:N}"));
        var key = BinaryPrimitives.ReadInt64BigEndian(hash);
        await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
    }

    public Task<int> CountWorkspacesAsync(Guid accountId, CancellationToken cancellationToken)
        => _context.Workspaces.AsNoTracking().CountAsync(w => w.AccountId == accountId && w.DeletedAt == null, cancellationToken);

    public async Task<int> CountConnectionsAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        // A connect counts and inserts in its request transaction: two at once must not both take the last slot.
        if (_context.Database.CurrentTransaction is not null)
            await LockAdmissionAsync("connection", workspaceId, cancellationToken);

        return await _context.IntegrationConnections.AsNoTracking().CountAsync(c =>
            c.WorkspaceId == workspaceId && c.DeletedAt == null && c.Status != IntegrationConnectionStatus.Revoked, cancellationToken);
    }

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
