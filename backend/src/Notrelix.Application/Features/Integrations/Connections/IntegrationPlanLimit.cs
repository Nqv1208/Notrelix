using Notrelix.Application.Features.Billing.Public;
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
        BillingCapabilityFact? fact;
        try
        {
            fact = await billing.GetCapabilityAsync(accountId, workspaceId, BillingCapabilityCode.ConnectionCount, 1, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            throw new BillingUnavailableException(failure);
        }

        if (fact is null)
            throw new BillingUnavailableException();
        if (fact.WhyRefused() is not { } refusal)
            return;
        if (refusal == BillingRefusal.NotIncluded)
            throw new ForbiddenException("Your plan does not include integrations.", Common.Security.AccessDenialCodes.FeatureNotEnabled);

        var allowed = fact.Limit ?? 0;
        throw new UnprocessableException(
            $"Your plan allows {allowed} {(allowed == 1 ? "connection" : "connections")} in a workspace. Upgrade the plan to connect another.",
            "plan.limit_reached")
        {
            Extensions = BillingRefusalReasons.Details(refusal),
        };
    }
}
