using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Features.Analytics.Placements.Services;

namespace Notrelix.Infrastructure.Messaging.Consumers.Analytics;

/// <summary>
/// The named list of Work facts that change where an item is counted. Each consumer is a thin inbound adapter: the fact
/// says which item changed, and <see cref="WorkspaceWorkItemPlacementService"/> makes that item's row equal to the
/// producer. The Platform dedup filter drops a redelivered event and commits the row with its claim, so a crash before
/// the commit leaves neither. A fact without workspace scope is not projectable and is skipped.
/// </summary>
internal static class PlacementProjection
{
    internal const string OrderingReason =
        "Order-insensitive by construction: the fact only names the item, and the projection is made equal to the producer's current placement under a per-item lock, so any delivery order ends at the same row.";

    internal static Task ItemChangedAsync(
        WorkspaceWorkItemPlacementService service, Guid? workspaceId, Guid itemId, CancellationToken cancellationToken) =>
        workspaceId is { } id ? service.SyncItemAsync(id, itemId, cancellationToken) : Task.CompletedTask;
}

[OrderingNotApplicable(PlacementProjection.OrderingReason)]
public sealed class BoardItemCreatedPlacementConsumer(WorkspaceWorkItemPlacementService service)
    : IConsumer<BoardItemCreatedIntegrationEventV2>
{
    public Task Consume(ConsumeContext<BoardItemCreatedIntegrationEventV2> context) =>
        PlacementProjection.ItemChangedAsync(service, context.Message.WorkspaceId, context.Message.ItemId, context.CancellationToken);
}

[OrderingNotApplicable(PlacementProjection.OrderingReason)]
public sealed class BoardItemMovedPlacementConsumer(WorkspaceWorkItemPlacementService service)
    : IConsumer<BoardItemMovedIntegrationEventV2>
{
    public Task Consume(ConsumeContext<BoardItemMovedIntegrationEventV2> context) =>
        PlacementProjection.ItemChangedAsync(service, context.Message.WorkspaceId, context.Message.ItemId, context.CancellationToken);
}

/// <summary>A sub-item follows its parent to the new board without a fact of its own, so the family is synced together.</summary>
[OrderingNotApplicable(PlacementProjection.OrderingReason)]
public sealed class BoardItemMovedToBoardPlacementConsumer(WorkspaceWorkItemPlacementService service)
    : IConsumer<BoardItemMovedToBoardIntegrationEvent>
{
    public Task Consume(ConsumeContext<BoardItemMovedToBoardIntegrationEvent> context) =>
        service.SyncItemWithSubItemsAsync(context.Message.WorkspaceIdValue, context.Message.ItemId, context.CancellationToken);
}

/// <summary>An archived item keeps its row with the archive flag, so archived items stay countable.</summary>
[OrderingNotApplicable(PlacementProjection.OrderingReason)]
public sealed class BoardItemArchivedPlacementConsumer(WorkspaceWorkItemPlacementService service)
    : IConsumer<BoardItemArchivedIntegrationEventV2>
{
    public Task Consume(ConsumeContext<BoardItemArchivedIntegrationEventV2> context) =>
        PlacementProjection.ItemChangedAsync(service, context.Message.WorkspaceId, context.Message.ItemId, context.CancellationToken);
}

[OrderingNotApplicable(PlacementProjection.OrderingReason)]
public sealed class BoardItemUnarchivedPlacementConsumer(WorkspaceWorkItemPlacementService service)
    : IConsumer<BoardItemUnarchivedIntegrationEvent>
{
    public Task Consume(ConsumeContext<BoardItemUnarchivedIntegrationEvent> context) =>
        PlacementProjection.ItemChangedAsync(service, context.Message.WorkspaceIdValue, context.Message.ItemId, context.CancellationToken);
}

/// <summary>An item in the trash is not counted: its row goes, and a restore brings it back from the producer.</summary>
[OrderingNotApplicable(PlacementProjection.OrderingReason)]
public sealed class BoardItemDeletedPlacementConsumer(WorkspaceWorkItemPlacementService service)
    : IConsumer<BoardItemDeletedIntegrationEvent>
{
    public Task Consume(ConsumeContext<BoardItemDeletedIntegrationEvent> context) =>
        PlacementProjection.ItemChangedAsync(service, context.Message.WorkspaceIdValue, context.Message.ItemId, context.CancellationToken);
}

[OrderingNotApplicable(PlacementProjection.OrderingReason)]
public sealed class BoardItemRestoredPlacementConsumer(WorkspaceWorkItemPlacementService service)
    : IConsumer<BoardItemRestoredIntegrationEvent>
{
    public Task Consume(ConsumeContext<BoardItemRestoredIntegrationEvent> context) =>
        PlacementProjection.ItemChangedAsync(service, context.Message.WorkspaceIdValue, context.Message.ItemId, context.CancellationToken);
}
