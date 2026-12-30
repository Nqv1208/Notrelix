using Notrelix.Application.Features.Billing.Public.Facts;

namespace Notrelix.Testing.Application.Fakes;

/// <summary>Billing facts that grant every capability without a limit, for tests that do not exercise a plan.</summary>
public sealed class FakeBillingCapabilityFacts : IBillingCapabilityFacts
{
    public Task<BillingCapabilityFact?> GetCapabilityAsync(
        Guid accountId, Guid workspaceId, string capabilityCode, int requestedAmount, CancellationToken cancellationToken)
        => Task.FromResult<BillingCapabilityFact?>(new BillingCapabilityFact(true, null, 0, null));
}
