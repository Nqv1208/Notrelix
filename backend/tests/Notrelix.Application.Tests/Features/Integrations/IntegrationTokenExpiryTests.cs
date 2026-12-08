using Notrelix.Application.Features.Integrations.Connections;

namespace Notrelix.Application.Tests.Features.Integrations;

public class IntegrationTokenExpiryTests
{
    private static readonly DateTimeOffset Issued = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AStatedLifetime_ExpiresThatManySecondsAfterIssue()
        => IntegrationTokenExpiry.At(Issued, 3600).Should().Be(Issued.AddHours(1));

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-5)]
    public void NoUsableLifetime_MeansNoExpiry(int? seconds)
        => IntegrationTokenExpiry.At(Issued, seconds).Should().BeNull("nothing is scheduled to renew a token whose lifetime is unknown");
}
