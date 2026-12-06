using Microsoft.Extensions.Options;

using Notrelix.Infrastructure.Observability.HealthChecks;

namespace Notrelix.Infrastructure.Tests.Options;

public sealed class OutboxHealthCheckOptionsValidatorTests
{
    private static ValidateOptionsResult Validate(OutboxHealthCheckOptions options) =>
        new OutboxHealthCheckOptionsValidator().Validate(null, options);

    [Fact]
    public void The_defaults_are_valid()
    {
        Validate(new OutboxHealthCheckOptions()).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 15, 1)]
    [InlineData(5, 5, 1)]
    [InlineData(5, 3, 1)]
    [InlineData(5, 15, 0)]
    public void A_threshold_that_cannot_order_the_states_fails_startup_validation(int degraded, int unhealthy, int dead)
    {
        var result = Validate(new OutboxHealthCheckOptions
        {
            DegradedPendingAgeMinutes = degraded,
            UnhealthyPendingAgeMinutes = unhealthy,
            UnhealthyDeadLetterCount = dead,
        });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("HealthChecks:Outbox");
    }
}
