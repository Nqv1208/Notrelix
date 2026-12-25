namespace Notrelix.Infrastructure.Messaging.Consumers.Automation;

public sealed class BoardItemMemberAssignedAutomationConsumerDefinition
    : ConsumerDefinition<BoardItemMemberAssignedAutomationConsumer>
{
    public BoardItemMemberAssignedAutomationConsumerDefinition()
    {
        EndpointName = "notrelix-automation-board-item-member-assigned-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<BoardItemMemberAssignedAutomationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
        });
    }
}

public sealed class BoardItemMovedAutomationConsumerDefinition
    : ConsumerDefinition<BoardItemMovedAutomationConsumer>
{
    public BoardItemMovedAutomationConsumerDefinition()
    {
        EndpointName = "notrelix-automation-board-item-moved-v2";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<BoardItemMovedAutomationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
        });
    }
}

public sealed class BoardItemCreatedAutomationConsumerDefinition
    : ConsumerDefinition<BoardItemCreatedAutomationConsumer>
{
    public BoardItemCreatedAutomationConsumerDefinition()
    {
        EndpointName = "notrelix-automation-board-item-created-v2";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<BoardItemCreatedAutomationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
        });
    }
}

public sealed class AutomationMoveItemDispatchConsumerDefinition
    : ConsumerDefinition<AutomationMoveItemDispatchConsumer>
{
    public AutomationMoveItemDispatchConsumerDefinition()
    {
        EndpointName = "notrelix-automation-move-item-dispatch-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<AutomationMoveItemDispatchConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
        });
    }
}

public sealed class N8nDispatchConsumerDefinition
    : ConsumerDefinition<N8nDispatchConsumer>
{
    internal const int RetryLimit = 3;
    internal static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(200);

    public N8nDispatchConsumerDefinition()
    {
        EndpointName = N8nDispatchProtocolEndpoints.DispatchEndpointName;
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<N8nDispatchConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(RetryLimit, RetryInterval);
            r.Ignore<ArgumentException>();
        });
    }
}

public sealed class WorkspaceMemberRemovedAutomationConsumerDefinition
    : ConsumerDefinition<WorkspaceMemberRemovedAutomationConsumer>
{
    public WorkspaceMemberRemovedAutomationConsumerDefinition()
    {
        EndpointName = "notrelix-automation-workspace-member-removed-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<WorkspaceMemberRemovedAutomationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
        });
    }
}

public sealed class WorkspaceMemberSuspendedAutomationConsumerDefinition
    : ConsumerDefinition<WorkspaceMemberSuspendedAutomationConsumer>
{
    public WorkspaceMemberSuspendedAutomationConsumerDefinition()
    {
        EndpointName = "notrelix-automation-workspace-member-suspended-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<WorkspaceMemberSuspendedAutomationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
        });
    }
}

public sealed class WorkspaceMemberRoleChangedAutomationConsumerDefinition
    : ConsumerDefinition<WorkspaceMemberRoleChangedAutomationConsumer>
{
    public WorkspaceMemberRoleChangedAutomationConsumerDefinition()
    {
        EndpointName = "notrelix-automation-workspace-member-role-changed-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<WorkspaceMemberRoleChangedAutomationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
        });
    }
}

public sealed class BoardArchivedAutomationConsumerDefinition
    : ConsumerDefinition<BoardArchivedAutomationConsumer>
{
    public BoardArchivedAutomationConsumerDefinition()
    {
        EndpointName = "notrelix-automation-board-archived-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<BoardArchivedAutomationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
        });
    }
}

public sealed class BoardUnarchivedAutomationConsumerDefinition
    : ConsumerDefinition<BoardUnarchivedAutomationConsumer>
{
    public BoardUnarchivedAutomationConsumerDefinition()
    {
        EndpointName = "notrelix-automation-board-unarchived-v1";
        ConcurrentMessageLimit = 4;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<BoardUnarchivedAutomationConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.PrefetchCount = 8;
        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Interval(3, TimeSpan.FromMilliseconds(200));
            r.Ignore<ArgumentException>();
        });
    }
}
