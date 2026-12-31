using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Features.Billing.Provider;
using Notrelix.Application.Features.Billing.Subscriptions;

namespace Notrelix.Application.Tests.Features.Billing;

public class BillingSeatQuantityRunnerTests
{
    [Theory]
    [InlineData(BillingProviderErrors.Rejected, false, 3, 2)]
    [InlineData(BillingProviderErrors.Unavailable, true, 1, 0)]
    [InlineData(BillingProviderErrors.NotConfigured, false, 1, 0)]
    public async Task ARefusedSubscriptionIsSkipped_ButAProviderThatIsAwayEndsThePass(string code, bool retryable, int asked, int settled)
    {
        var store = new Mock<IBillingSeatQuantityStore>();
        store.Setup(s => s.ListMismatchedAsync(100, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new(Guid.NewGuid(), "sub_1", 4), new(Guid.NewGuid(), "sub_2", 1), new(Guid.NewGuid(), "sub_3", 9)]);
        var provider = new Mock<IBillingSubscriptionProvider>();
        provider.Setup(p => p.SetQuantityAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync((string _, int quantity, CancellationToken _, string? _) => BillingProviderResult<ProviderSubscriptionQuantity>.Success(new(quantity)));
        provider.Setup(p => p.SetQuantityAsync("sub_1", 4, It.IsAny<CancellationToken>(), It.IsAny<string?>()))
            .ReturnsAsync(BillingProviderResult<ProviderSubscriptionQuantity>.Failure(code, retryable));

        var result = await new BillingSeatQuantityRunner(store.Object, provider.Object, NullLogger<BillingSeatQuantityRunner>.Instance)
            .RunOnceAsync(100, CancellationToken.None);

        result.Should().Be(settled);
        provider.Invocations.Should().HaveCount(asked);
    }
}
