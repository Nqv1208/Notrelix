using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Public.Facts;

namespace Notrelix.Application.Features.Billing.Entitlements.Services;

/// <summary>
/// Producer-owned implementation of the Billing capability surface. The
/// database-backed entitlement/usage decision lives inside Billing where that
/// commercial policy belongs; consumers only see the stable capability fact.
/// </summary>
public sealed class BillingCapabilityFactsProvider : IBillingCapabilityFacts
{
    private readonly IBillingDbContext _context;
    private readonly IBillingUsageReader _usageReader;
    private readonly BillingLimitResolver _limits;

    public BillingCapabilityFactsProvider(
        IBillingDbContext context,
        IBillingUsageReader usageReader,
        BillingLimitResolver limits)
    {
        _context = context;
        _usageReader = usageReader;
        _limits = limits;
    }

    public Task<BillingCapabilityFact?> GetCapabilityAsync(
        Guid accountId,
        Guid workspaceId,
        string capabilityCode,
        int requestedAmount,
        CancellationToken cancellationToken) =>
        BillingAvailability.DecideAsync<BillingCapabilityFact?>(async () =>
            await DecideAsync(accountId, workspaceId, capabilityCode, requestedAmount, cancellationToken));

    private async Task<BillingCapabilityFact> DecideAsync(
        Guid accountId,
        Guid workspaceId,
        string capabilityCode,
        int requestedAmount,
        CancellationToken cancellationToken)
    {
        var limit = await _limits.ResolveAsync(accountId, workspaceId, capabilityCode, cancellationToken);
        var usedAmount = await UsedAsync(accountId, workspaceId, capabilityCode, cancellationToken);

        // Not included keeps the number it was granted (a zero grant says 0, a plan without the capability says nothing).
        if (!limit.IsIncluded)
            return new BillingCapabilityFact(IsAvailable: false, Limit: limit.Max, Used: usedAmount, Remaining: limit.Max);

        return limit.Max is { } max
            ? Finite(max, usedAmount, requestedAmount)
            : new BillingCapabilityFact(IsAvailable: true, Limit: null, Used: usedAmount, Remaining: null);
    }

    private static BillingCapabilityFact Finite(int limit, int usedAmount, int requestedAmount)
        => new(
            IsAvailable: usedAmount + requestedAmount <= limit,
            Limit: limit,
            Used: usedAmount,
            Remaining: Math.Max(0, limit - usedAmount));

    /// <summary>
    /// Used authority per capability. Automation rules are metered by the usage
    /// ledger, summed across the account's workspaces that are not deleted (the
    /// caller's row visibility would stop at its own); seats and storage are
    /// counted live across the account.
    /// Storage is reported in whole GB, rounded up.
    /// </summary>
    private async Task<int> UsedAsync(
        Guid accountId, Guid workspaceId, string capabilityCode, CancellationToken cancellationToken)
    {
        Guid? asker = workspaceId == Guid.Empty ? null : workspaceId;
        switch (capabilityCode.Trim().ToUpperInvariant())
        {
            case BillingCapabilityCode.MemberSeat:
                return (await _usageReader.GetAccountUsageAsync(accountId, asker, cancellationToken)).MemberSeats;
            case BillingCapabilityCode.GuestSeat:
                return (await _usageReader.GetAccountUsageAsync(accountId, asker, cancellationToken)).GuestSeats;
            case BillingCapabilityCode.WorkspaceCount:
                return await _usageReader.CountWorkspacesAsync(accountId, cancellationToken);
            case BillingCapabilityCode.ConnectionCount:
                return await _usageReader.CountConnectionsAsync(workspaceId, cancellationToken);
            case BillingCapabilityCode.StorageGb:
                var bytes = await _usageReader.GetStorageBytesAsync(accountId, asker, cancellationToken);
                return (int)Math.Ceiling(bytes / (double)BytesPerGb);
            case BillingCapabilityCode.AutomationRule:
                return (int)await _usageReader.GetCapacityUsedAsync(
                    accountId, asker, BillingCapabilityCode.AutomationRule, cancellationToken);
            default:
                var ledger = await _context.FeatureUsageLedger
                    .Where(f => f.AccountId == accountId && f.FeatureCode == capabilityCode)
                    .SumAsync(f => (decimal?)f.Delta, cancellationToken) ?? 0;
                return (int)ledger;
        }
    }

    public const long BytesPerGb = 1024L * 1024 * 1024;
}
