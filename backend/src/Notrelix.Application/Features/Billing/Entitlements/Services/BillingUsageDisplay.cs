using Notrelix.Application.Features.Billing.Abstractions;

namespace Notrelix.Application.Features.Billing.Entitlements.Services;

/// <summary>Usage as people read it.</summary>
internal static class BillingUsageDisplay
{
    /// <summary>Storage is shown to two decimals so a few megabytes do not read as a whole gigabyte.</summary>
    public static async Task<decimal> StorageUsedGbAsync(
        this IBillingUsageReader usage, Guid accountId, Guid workspaceId, CancellationToken cancellationToken)
    {
        var bytes = await BillingAvailability.DecideAsync(
            () => usage.GetStorageBytesAsync(accountId, workspaceId, cancellationToken));
        return Math.Round(bytes / (decimal)BillingCapabilityFactsProvider.BytesPerGb, 2);
    }
}
