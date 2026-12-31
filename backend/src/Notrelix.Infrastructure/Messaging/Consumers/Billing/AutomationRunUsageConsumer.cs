using Notrelix.Application.Events.Automation;
using Notrelix.Application.Features.Billing.Usage;
using Notrelix.Domain.Billing.Usage;

namespace Notrelix.Infrastructure.Messaging.Consumers.Billing;

/// <summary>Counts one run for each successful automation execution. The execution id is the fact's identity.</summary>
[OrderingNotApplicable("Each execution counts once, keyed by its id; the facts add up in any order.")]
public sealed class AutomationRunUsageConsumer(IBillingUsageStore usage) : IConsumer<AutomationExecutionSucceededV1>
{
    public Task Consume(ConsumeContext<AutomationExecutionSucceededV1> context)
    {
        var message = context.Message;
        return usage.RecordAsync(
            new MeteredUsage(
                message.AccountId!.Value, message.WorkspaceId!.Value, UsageMetrics.AutomationRun, 1,
                message.ExecutionId, message.OccurredAt),
            context.CancellationToken);
    }
}

public sealed class AutomationRunUsageConsumerDefinition : ConsumerDefinition<AutomationRunUsageConsumer>
{
    public AutomationRunUsageConsumerDefinition()
    {
        EndpointName = "notrelix-billing-automation-run-usage-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<AutomationRunUsageConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r => r.Interval(3, TimeSpan.FromMilliseconds(200)));
    }
}
