using Notrelix.Application.Features.Billing.Public.Facts;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>Billing answers for the integration handler tests: the plan allows another connection unless a test says otherwise.</summary>
internal static class IntegrationBillingFacts
{
    public static Mock<IBillingCapabilityFacts> Answering(BillingCapabilityFact? fact)
    {
        var billing = new Mock<IBillingCapabilityFacts>();
        billing.Setup(b => b.GetCapabilityAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), BillingCapabilityCode.ConnectionCount, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(fact);
        return billing;
    }

    public static Mock<IBillingCapabilityFacts> Allowing() => Answering(new BillingCapabilityFact(true, 3, 0, 3));
}
