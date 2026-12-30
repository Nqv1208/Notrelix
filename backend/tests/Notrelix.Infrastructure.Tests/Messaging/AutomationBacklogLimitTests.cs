using Notrelix.Application.Features.Automation.Operator;
using Notrelix.Infrastructure.Messaging.Consumers.Automation;
using Notrelix.Infrastructure.Messaging.Options;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure.Tests.Messaging;

public sealed class AutomationBacklogLimitTests
{
    /// <summary>A run that still uses its retries is not a backlog. Whoever raises a retry setting raises the limit too.</summary>
    [Fact]
    public void LaggingAfter_IsLongerThanARunWithAllItsBrokerRetries()
    {
        var bus = new RabbitMqOptions();
        var call = TimeSpan.FromSeconds(N8nOptions.HttpClientTimeoutSeconds);
        var delivery = (N8nDispatchConsumerDefinition.RetryLimit + 1) * call
            + N8nDispatchConsumerDefinition.RetryLimit * N8nDispatchConsumerDefinition.RetryInterval;
        var longest = (bus.RetryCount + 1) * delivery + bus.RetryCount * MessagingRegistration.MaxRetryInterval;

        longest.Should().BeLessThan(AutomationBacklogPolicy.LaggingAfter);
    }
}
