using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Billing.Subscriptions;

namespace Notrelix.Application.Tests.Features.Billing;

public class BillingAccountClosureRunnerTests
{
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task ARefusalGoesOnToTheNext_AndAProviderThatIsAwayStopsThePass(bool retryable, int asked)
    {
        var store = new Mock<IBillingAccountClosureStore>();
        store.Setup(s => s.ListRenewingAsync(10, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new(Guid.NewGuid(), "sub_1"), new(Guid.NewGuid(), "sub_2")]);
        var keys = new List<string>();
        var provider = new Mock<IBillingSubscriptionProvider>();
        provider.Setup(p => p.SetCancelAtPeriodEndAsync(It.IsAny<SetProviderCancellation>(), It.IsAny<CancellationToken>()))
            .Callback<SetProviderCancellation, CancellationToken>((r, _) => keys.Add(r.IdempotencyKey))
            .ReturnsAsync(BillingProviderResult<ProviderSubscriptionTerms>.Failure(BillingProviderErrors.Rejected, retryable));

        var stopped = await new BillingAccountClosureRunner(store.Object, provider.Object, NullLogger<BillingAccountClosureRunner>.Instance)
            .RunOnceAsync(10, CancellationToken.None);

        stopped.Should().Be(0);
        keys.Should().HaveCount(asked).And.OnlyHaveUniqueItems();
    }
}
