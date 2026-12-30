using Notrelix.Application.Events.Collaboration;
using Notrelix.Application.Events.Documents;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Events.Workspaces;
using Notrelix.Application.Features.Analytics.Abstractions;

namespace Notrelix.Infrastructure.Messaging.Consumers.Analytics;

/// <summary>
/// The named list of outbox facts the daily usage rollup counts. Each consumer adds one to the workspace day of the
/// fact's own time through <see cref="IUsageRollupWriter"/>; a fact without workspace scope is skipped. The Platform
/// dedup filter drops a redelivered event, so a count is added once per event and consumer.
/// </summary>
internal static class UsageRollup
{
    internal const string OrderingReason =
        "Order-insensitive by construction: the rollup only adds one to a daily counter keyed by the fact's own time, so any delivery order gives the same total.";

    internal static Task AddAsync(IUsageRollupWriter writer, Guid? workspaceId, UsageSignal signal, DateTimeOffset at, CancellationToken ct) =>
        workspaceId is { } id ? writer.RecordAsync(id, signal, at, ct) : Task.CompletedTask;
}

[OrderingNotApplicable(UsageRollup.OrderingReason)]
public sealed class BoardCreatedUsageConsumer(IUsageRollupWriter writer) : IConsumer<BoardCreatedIntegrationEvent>
{
    public Task Consume(ConsumeContext<BoardCreatedIntegrationEvent> context) =>
        UsageRollup.AddAsync(writer, context.Message.WorkspaceId, UsageSignal.BoardCreated, context.Message.OccurredAt, context.CancellationToken);
}

[OrderingNotApplicable(UsageRollup.OrderingReason)]
public sealed class BoardItemCreatedUsageConsumer(IUsageRollupWriter writer) : IConsumer<BoardItemCreatedIntegrationEventV2>
{
    public Task Consume(ConsumeContext<BoardItemCreatedIntegrationEventV2> context) =>
        UsageRollup.AddAsync(writer, context.Message.WorkspaceId, UsageSignal.ItemCreated, context.Message.OccurredAt, context.CancellationToken);
}

[OrderingNotApplicable(UsageRollup.OrderingReason)]
public sealed class PageCreatedUsageConsumer(IUsageRollupWriter writer) : IConsumer<PageCreatedIntegrationEvent>
{
    public Task Consume(ConsumeContext<PageCreatedIntegrationEvent> context) =>
        UsageRollup.AddAsync(writer, context.Message.WorkspaceId, UsageSignal.PageCreated, context.Message.OccurredAt, context.CancellationToken);
}

[OrderingNotApplicable(UsageRollup.OrderingReason)]
public sealed class CommentCreatedUsageConsumer(IUsageRollupWriter writer) : IConsumer<CommentCreatedIntegrationEvent>
{
    public Task Consume(ConsumeContext<CommentCreatedIntegrationEvent> context) =>
        UsageRollup.AddAsync(writer, context.Message.WorkspaceId, UsageSignal.CommentCreated, context.Message.OccurredAt, context.CancellationToken);
}

[OrderingNotApplicable(UsageRollup.OrderingReason)]
public sealed class WorkspaceMemberAddedUsageConsumer(IUsageRollupWriter writer) : IConsumer<WorkspaceMemberAddedIntegrationEvent>
{
    public Task Consume(ConsumeContext<WorkspaceMemberAddedIntegrationEvent> context) =>
        UsageRollup.AddAsync(writer, context.Message.WorkspaceId, UsageSignal.MemberAdded, context.Message.OccurredAt, context.CancellationToken);
}

[OrderingNotApplicable(UsageRollup.OrderingReason)]
public sealed class AttachmentAddedUsageConsumer(IUsageRollupWriter writer) : IConsumer<AttachmentAddedIntegrationEvent>
{
    public Task Consume(ConsumeContext<AttachmentAddedIntegrationEvent> context) =>
        UsageRollup.AddAsync(writer, context.Message.WorkspaceId, UsageSignal.AttachmentAdded, context.Message.OccurredAt, context.CancellationToken);
}
