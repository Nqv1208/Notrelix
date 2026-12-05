using MassTransit;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Common.Context;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Features.Collaboration.Public.Watchers;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.Public.ItemNotifications;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Projections.Search;
using Notrelix.Infrastructure.Messaging.Consumers.Collaboration;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Infrastructure.Tests.Messaging.Consumers;

/// <summary>
/// UC-COL-B16: the creator and the assignee of an Item follow it without pressing Follow (owner decision 78.1),
/// once however often the fact arrives, and a fact with no actor follows nobody.
/// </summary>
public sealed class ItemFollowConsumersTests
{
    private static readonly Guid Account = Guid.NewGuid();
    private static readonly Guid Workspace = Guid.NewGuid();
    private static readonly Guid Board = Guid.NewGuid();
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly Guid Creator = Guid.NewGuid();
    private static readonly Guid Assignee = Guid.NewGuid();

    [Fact]
    public async Task TheCreatorFollowsTheItem_OnceWhenTheFactIsDeliveredAgain()
    {
        var (context, notifier, _) = Build();
        var consumer = new BoardItemCreatedFollowConsumer(notifier);
        var fact = new BoardItemCreatedIntegrationEventV2(
            Guid.NewGuid(), Account, Item, Board, Workspace, "Title", 1, Guid.NewGuid(), ActorUserId: Creator);

        await consumer.Consume(ConsumeFor(fact));
        await consumer.Consume(ConsumeFor(fact));

        var watcher = await context.ResourceWatchers.SingleAsync();
        watcher.UserId.Should().Be(Creator);
        watcher.Target.ResourceId.Should().Be(Item);
        watcher.WorkspaceId.Should().Be(Workspace);
    }

    [Fact]
    public async Task AnItemCreatedWithNoActorFollowsNobody()
    {
        var (context, notifier, _) = Build();
        var fact = new BoardItemCreatedIntegrationEventV2(
            Guid.NewGuid(), Account, Item, Board, Workspace, "Title", 1, Guid.NewGuid(), ActorUserId: null);

        await new BoardItemCreatedFollowConsumer(notifier).Consume(ConsumeFor(fact));

        context.ResourceWatchers.Should().BeEmpty();
    }

    [Fact]
    public async Task TheAssigneeFollowsTheItem_OnceWhenTheFactIsDeliveredAgain_AndIsToldUnlessTheyAssignedThemselves()
    {
        var (context, notifier, work) = Build();
        var consumer = new BoardItemMemberAssignedFollowConsumer(notifier, work);
        var other = Guid.NewGuid();
        var assigned = new BoardItemMemberAssignedIntegrationEvent(
            Guid.NewGuid(), Account, Workspace, Item, Assignee, other, Guid.NewGuid(), OccurredAt: DateTimeOffset.UtcNow);

        await consumer.Consume(ConsumeFor(assigned));
        await consumer.Consume(ConsumeFor(assigned));

        (await context.ResourceWatchers.SingleAsync()).UserId.Should().Be(Assignee);
        context.NotificationRecipients.Should().ContainSingle(r => r.RecipientUserId == Assignee, "told once, on both deliveries");

        var self = new BoardItemMemberAssignedIntegrationEvent(
            Guid.NewGuid(), Account, Workspace, Item, other, other, Guid.NewGuid(), OccurredAt: DateTimeOffset.UtcNow);
        await consumer.Consume(ConsumeFor(self));

        context.ResourceWatchers.Should().HaveCount(2, "the person who assigned themselves follows too");
        context.NotificationRecipients.Should().NotContain(r => r.RecipientUserId == other, "nobody is told of their own act");
    }

    private static ConsumeContext<T> ConsumeFor<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    private static (ApplicationDbContext Context, ItemFollowerNotifier Notifier, IWorkItemNotificationFacts Work) Build()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        var context = new TestContext(options, tenant);

        var work = new Mock<IWorkItemNotificationFacts>();
        work.Setup(w => w.FindAsync(Workspace, Item, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkItemNotificationFacts(Board, "Item", false, null));
        var visibility = new Mock<IResourceVisibility>();
        visibility.Setup(v => v.VisibleBoardIdsAsync(Workspace, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { Board });
        var followers = new Mock<IResourceFollowers>();
        followers.Setup(f => f.FollowerIdsAsync(ItemFollowerNotifier.BoardItemKind, Item, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var notifier = new ItemFollowerNotifier(context, context, followers.Object, new ItemAudience(work.Object, visibility.Object));
        return (context, notifier, work.Object);
    }

    private sealed class TestContext(DbContextOptions<ApplicationDbContext> options, ICurrentTenantContext tenant)
        : ApplicationDbContext(options, tenant)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Ignore<SearchDocumentRecord>();
        }
    }
}
