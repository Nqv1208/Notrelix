using Notrelix.Application.Features.Billing.Public.Facts;

namespace Notrelix.Application.Features.Integrations.Connections;

/// <summary>
/// Asks Billing whether the workspace's plan has room for one more live connection (every provider counts).
/// Billing counts the live connections itself, and inside a write it holds the workspace's admission lock until commit.
/// </summary>
internal static class IntegrationPlanLimit
{
    public static async Task EnsureRoomAsync(
        IBillingCapabilityFacts billing,
        Guid accountId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var fact = await billing.GetCapabilityAsync(accountId, workspaceId, BillingCapabilityCode.ConnectionCount, 1, cancellationToken);
        BillingCapabilityDenial.ThrowIfDenied(
            fact,
            "Your plan does not include integrations.",
            $"Your plan allows {fact?.Limit} {(fact?.Limit == 1 ? "connection" : "connections")} in a workspace. Upgrade the plan to connect another.");
    }
}
