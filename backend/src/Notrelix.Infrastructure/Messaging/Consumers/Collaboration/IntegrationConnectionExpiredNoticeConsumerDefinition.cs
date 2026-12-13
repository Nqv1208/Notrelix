using Notrelix.Domain.Common.Exceptions;

namespace Notrelix.Infrastructure.Messaging.Consumers.Collaboration;

public sealed class IntegrationConnectionExpiredNoticeConsumerDefinition : ConsumerDefinition<IntegrationConnectionExpiredNoticeConsumer>
{
    public IntegrationConnectionExpiredNoticeConsumerDefinition()
    {
        EndpointName = "notrelix-collab-connection-expired-notice-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<IntegrationConnectionExpiredNoticeConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
            r.Ignore<DomainException>();
        });
    }
}
