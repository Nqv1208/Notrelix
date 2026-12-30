using MassTransit;
using Notrelix.Application.Events.Collaboration;
using Notrelix.Application.Events.Documents;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Events.Workspaces;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Infrastructure.Messaging.Consumers.Analytics;

namespace Notrelix.Infrastructure.Tests.Messaging.Consumers;

/// <summary>
/// The usage rollup consumers: each named outbox fact adds one occurrence of its own signal to the fact's workspace
/// and time; a fact with no workspace adds nothing.
/// </summary>
public sealed class UsageRollupConsumersTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 13, 22, 30, 0, TimeSpan.Zero);
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Actor = Guid.CreateVersion7();

    private sealed class FakeWriter : IUsageRollupWriter
    {
        public List<(Guid Workspace, UsageSignal Signal, DateTimeOffset At)> Calls { get; } = [];

        public Task RecordAsync(Guid workspaceId, UsageSignal signal, DateTimeOffset occurredAt, CancellationToken cancellationToken)
        {
            Calls.Add((workspaceId, signal, occurredAt));
            return Task.CompletedTask;
        }
    }

    private static ConsumeContext<T> Context<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    [Fact]
    public async Task EveryNamedFact_AddsItsOwnSignal_ToTheFactsWorkspaceAndTime()
    {
        var writer = new FakeWriter();
        var correlation = Guid.CreateVersion7();

        await new BoardCreatedUsageConsumer(writer).Consume(Context(
            new BoardCreatedIntegrationEvent(Guid.CreateVersion7(), Account, Guid.CreateVersion7(), Workspace, "Roadmap", correlation, Actor, null, At)));
        await new BoardItemCreatedUsageConsumer(writer).Consume(Context(
            new BoardItemCreatedIntegrationEventV2(Guid.CreateVersion7(), Account, Guid.CreateVersion7(), Guid.CreateVersion7(), Workspace, "Task", 1, correlation, Actor, null, At)));
        await new PageCreatedUsageConsumer(writer).Consume(Context(
            new PageCreatedIntegrationEvent(Guid.CreateVersion7(), Account, Guid.CreateVersion7(), Workspace, "Notes", null, correlation, Actor, null, At)));
        await new CommentCreatedUsageConsumer(writer).Consume(Context(
            new CommentCreatedIntegrationEvent(Guid.CreateVersion7(), Account, Guid.CreateVersion7(), Workspace, "Item", Guid.CreateVersion7(), Actor, "text", correlation, Actor, null, At)));
        await new WorkspaceMemberAddedUsageConsumer(writer).Consume(Context(
            new WorkspaceMemberAddedIntegrationEvent(Guid.CreateVersion7(), Account, Workspace, Actor, "Member", correlation, Actor, null, At)));
        await new AttachmentAddedUsageConsumer(writer).Consume(Context(
            new AttachmentAddedIntegrationEvent(Guid.CreateVersion7(), Account, Workspace, Guid.CreateVersion7(), "Item", Guid.CreateVersion7(), correlation, Actor, null, At)));

        writer.Calls.Should().Equal(
            (Workspace, UsageSignal.BoardCreated, At),
            (Workspace, UsageSignal.ItemCreated, At),
            (Workspace, UsageSignal.PageCreated, At),
            (Workspace, UsageSignal.CommentCreated, At),
            (Workspace, UsageSignal.MemberAdded, At),
            (Workspace, UsageSignal.AttachmentAdded, At));
    }

    [Fact]
    public async Task AFactWithoutAWorkspace_AddsNothing()
    {
        var writer = new FakeWriter();

        await new BoardCreatedUsageConsumer(writer).Consume(Context(
            new BoardCreatedIntegrationEvent(Guid.CreateVersion7(), Account, Guid.CreateVersion7(), null, "Roadmap", Guid.CreateVersion7(), Actor, null, At)));

        writer.Calls.Should().BeEmpty();
    }
}
