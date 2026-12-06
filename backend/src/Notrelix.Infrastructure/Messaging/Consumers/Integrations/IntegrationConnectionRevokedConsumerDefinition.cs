namespace Notrelix.Infrastructure.Messaging.Consumers.Integrations;

public sealed class IntegrationConnectionRevokedConsumerDefinition
    : ConsumerDefinition<IntegrationConnectionRevokedConsumer>
{
    public IntegrationConnectionRevokedConsumerDefinition()
    {
        EndpointName = "notrelix-integrations-connection-revoked-v1";
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<IntegrationConnectionRevokedConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        // Only a provider that could not be reached is redelivered here, within the bounded budget.
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Intervals(IntegrationGrantRevokePolicy.RedeliveryIntervals.ToArray());
            r.Handle<IntegrationProviderRevokeRetryableException>();
        });
    }
}
