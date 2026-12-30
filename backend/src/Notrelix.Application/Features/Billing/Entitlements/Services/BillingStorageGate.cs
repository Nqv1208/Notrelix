using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Public;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Billing.Public.Storage;

namespace Notrelix.Application.Features.Billing.Entitlements.Services;

/// <summary>
/// Decides on exact bytes: the limit is whole gigabytes, but rounding the usage would refuse a file while space is left. The
/// bytes are counted only when a number limits them, and an overdue payment does not stop an upload (only new people wait).
/// </summary>
public sealed class BillingStorageGate : IBillingStorageGate
{
    private readonly BillingLimitResolver _limits;
    private readonly IBillingUsageReader _usage;

    public BillingStorageGate(BillingLimitResolver limits, IBillingUsageReader usage)
    {
        _limits = limits;
        _usage = usage;
    }

    public Task<BillingDecision> PreviewAsync(Guid accountId, Guid workspaceId, long bytes, CancellationToken cancellationToken) =>
        BillingAvailability.DecideAsync(() => DecideAsync(accountId, workspaceId, bytes, serialise: false, cancellationToken));

    public Task<BillingDecision> ReserveAsync(Guid accountId, Guid workspaceId, long bytes, CancellationToken cancellationToken) =>
        BillingAvailability.DecideAsync(() => DecideAsync(accountId, workspaceId, bytes, serialise: true, cancellationToken));

    private async Task<BillingDecision> DecideAsync(
        Guid accountId, Guid workspaceId, long bytes, bool serialise, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);

        var limit = await _limits.ResolveAsync(accountId, workspaceId, BillingCapabilityCode.StorageGb, cancellationToken);
        if (serialise && limit.Max > 0)
        {
            await _usage.LockStorageAdmissionAsync(accountId, cancellationToken);
            // Read again: the limit may have changed while this upload waited for the one before it.
            limit = await _limits.ResolveAsync(accountId, workspaceId, BillingCapabilityCode.StorageGb, cancellationToken);
        }

        if (!limit.IsIncluded || limit.Max is 0)
            return BillingDecision.Refused(BillingRefusal.NotIncluded);
        if (limit.Max is not { } gigabytes)
            return BillingDecision.Allowed;

        var used = await _usage.GetStorageBytesAsync(accountId, workspaceId, cancellationToken);
        var free = (gigabytes * BillingCapabilityFactsProvider.BytesPerGb) - used;
        return bytes <= free ? BillingDecision.Allowed : BillingDecision.Refused(BillingRefusal.LimitReached);
    }
}
