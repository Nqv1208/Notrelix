using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Automation.Events;
using Notrelix.Domain.Automation.RulesEngine;

namespace Notrelix.Infrastructure.Messaging.Consumers.Automation;

/// <summary>UC-AUT-B08: the Integrations fact starts the workspace's matching rules.</summary>
[OrderingNotApplicable("Each provider fact independently triggers rule evaluation and is deduplicated by its own id.")]
public sealed class ProviderEventAutomationConsumer(N8nAutomationRuleEvaluator evaluator) : IConsumer<ProviderEventReceivedV1>
{
    public Task Consume(ConsumeContext<ProviderEventReceivedV1> context)
    {
        var message = context.Message;
        return evaluator.ExecuteAsync(
            new AutomationTriggerContext(
                message.AccountIdValue, message.WorkspaceIdValue, ProviderEventTrigger.Type, message.EventId, null,
                message.CorrelationId, null, message.OccurredAt,
                RepositoryId: message.RepositoryId, ProviderEvent: message.Kind),
            context.CancellationToken);
    }
}

public sealed class ProviderEventAutomationConsumerDefinition : ConsumerDefinition<ProviderEventAutomationConsumer>
{
    public ProviderEventAutomationConsumerDefinition()
    {
        EndpointName = "notrelix-automation-provider-event-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<ProviderEventAutomationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r => r.Interval(3, TimeSpan.FromMilliseconds(200)));
    }
}
