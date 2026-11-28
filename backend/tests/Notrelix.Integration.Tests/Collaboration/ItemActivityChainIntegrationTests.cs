using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.EventMappers.WorkManagement;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Features.Collaboration.Activity;
using Notrelix.Domain.Common;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Fields;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.WorkManagement.Labels;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.CrossContext.Collaboration.WorkManagement;
using Notrelix.Infrastructure.Data.Interceptors;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Events;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Infrastructure.Messaging.Consumers.Collaboration;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Collaboration;

/// <summary>
/// UC-COL-D02 on the real stack: an item's facts (created, renamed, moved to another group, dates set, a field changed, assigned, unassigned,
/// label added and removed, archived, unarchived, deleted, restored, moved to another board) go through the real outbox once each with the change, and the
/// Collaboration consumers turn each into exactly one history line, in order, even when everything is delivered twice.
/// Checklist facts are proven the same way in WorkChecklistIntegrationTests.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class ItemActivityChainIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UtcNow;
    private readonly PostgresTestContainer _db;

    public ItemActivityChainIntegrationTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync() => await new DatabaseReset(_db.OwnerConnectionString).ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static ICurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private static readonly IReadOnlyList<IIntegrationEventMapper> Mappers =
        [new BoardEventMapper(), new BoardItemDatesEventMapper(), new BoardItemLifecycleEventMapper(), new BoardItemMemberAssignedEventMapper(), new BoardItemLabelEventMapper()];

    private static DomainEventInterceptor Outbox()
    {
        var services = new ServiceCollection();
        foreach (var mapper in Mappers) services.AddSingleton(mapper);
        return new DomainEventInterceptor(
            new FixedClock(T0),
            new EventTypeRegistry(),
            ClassificationPolicy.CreateBuilder().Build(),
            DeliveryPolicy.CreateBuilder().Build(),
            new CompositeIntegrationEventMapper(services.BuildServiceProvider()),
            new IntegrationEventCollector());
    }

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    private static IEnumerable<IIntegrationEvent> FactsOf(IHasDomainEvents aggregate) =>
        aggregate.DomainEvents.SelectMany(e => Mappers.SelectMany(m => m.Map(e))).Select(m => m.IntegrationEvent).ToList();

    private static ConsumeContext<T> Ctx<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    private static Task Deliver(ItemActivityRecorder recorder, WorkItemActivityFactsAdapter work, IIntegrationEvent message) => message switch
    {
        BoardItemCreatedIntegrationEventV2 m => new ItemCreatedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemRenamedIntegrationEvent m => new ItemRenamedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemFieldValueChangedIntegrationEvent m => new ItemFieldChangedActivityConsumer(recorder, work).Consume(Ctx(m)),
        BoardItemMovedIntegrationEventV2 m => new ItemMovedActivityConsumer(recorder, work).Consume(Ctx(m)),
        BoardItemDatesChangedIntegrationEvent m => new ItemDatesChangedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemMemberAssignedIntegrationEvent m => new ItemAssignedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemMemberUnassignedIntegrationEvent m => new ItemUnassignedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemLabelAddedIntegrationEvent m => new ItemLabelAddedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemLabelRemovedIntegrationEvent m => new ItemLabelRemovedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemMovedToBoardIntegrationEvent m => new ItemMovedToBoardActivityConsumer(recorder, work).Consume(Ctx(m)),
        BoardItemArchivedIntegrationEventV2 m => new ItemArchivedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemUnarchivedIntegrationEvent m => new ItemUnarchivedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemDeletedIntegrationEvent m => new ItemDeletedActivityConsumer(recorder).Consume(Ctx(m)),
        BoardItemRestoredIntegrationEvent m => new ItemRestoredActivityConsumer(recorder).Consume(Ctx(m)),
        _ => Task.CompletedTask,
    };

    [Fact]
    public async Task ItemFacts_AreStagedOnce_AndBecomeOneHistoryLineEach_EvenWhenDeliveredTwice()
    {
        var accountId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var workspace = Workspace.Create(accountId, authorId, "Item WS", $"item-{Guid.NewGuid():N}", T0);
        var board = Board.Create(accountId, workspace.Id, authorId, "Roadmap", null, T0);
        var todo = BoardGroup.Create(accountId, workspace.Id, board.Id, "Todo", Color.Create("#808080"), FractionalIndex.Create("a0"), authorId, T0);
        var bug = Label.Create(accountId, workspace.Id, board.Id, "Bug", LabelColor.Create("#E53935"), authorId, T0);
        var other = Board.Create(accountId, workspace.Id, authorId, "Ops", null, T0);
        var inbox = BoardGroup.Create(accountId, workspace.Id, other.Id, "Inbox", Color.Create("#808080"), FractionalIndex.Create("a0"), authorId, T0);
        var effort = BoardField.Create(accountId, workspace.Id, board.Id, "Effort", FieldType.Number, FieldSettings.Empty(), FractionalIndex.Create("a0"), authorId, T0);
        var done = BoardGroup.Create(accountId, workspace.Id, board.Id, "Done", Color.Create("#00A000"), FractionalIndex.Create("a1"), authorId, T0);
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.Workspaces.Add(workspace);
            seed.Boards.AddRange(board, other);
            seed.BoardGroups.AddRange(todo, done, inbox);
            seed.Labels.Add(bug);
            seed.BoardFields.Add(effort);
            await seed.SaveChangesAsync();
        }

        var facts = new List<IIntegrationEvent>();
        await using var context = _db.CreateOwnerContext(SystemTenant(), Outbox());
        async Task Step(IHasDomainEvents aggregate, Action change)
        {
            change();
            facts.AddRange(FactsOf(aggregate));
            await context.SaveChangesAsync();
        }

        var item = BoardItem.CreateRoot(accountId, workspace.Id, board.Id, todo.Id, "Ship v1", FractionalIndex.Create("a0"), authorId, T0);
        await Step(item, () => context.BoardItems.Add(item));
        await Step(item, () => item.Rename("Ship v1.0", authorId, T0.AddMinutes(1)));
        await Step(item, () => item.MoveToGroup(BoardGroupRef.From(done), FractionalIndex.Create("a0"), authorId, T0.AddMinutes(2)));
        await Step(item, () => item.SetTimeline(T0.AddDays(1), T0.AddDays(3), authorId, T0.AddMinutes(3)));
        await Step(item, () => item.UpdateFieldValue(effort, FieldValue.Create(JsonValue.Create("5")), authorId, T0.AddMinutes(3.1)));
        var assignee = BoardItemMember.Create(accountId, workspace.Id, board.Id, item.Id, Guid.NewGuid(), authorId, T0.AddMinutes(3.2));
        await Step(assignee, () => context.BoardItemMembers.Add(assignee));
        await Step(assignee, () => { assignee.RecordUnassignment(authorId, T0.AddMinutes(3.3)); context.BoardItemMembers.Remove(assignee); });
        var label = BoardItemLabel.Create(accountId, workspace.Id, board.Id, item.Id, bug.Id, authorId, T0.AddMinutes(3.4));
        await Step(label, () => { context.BoardItemLabels.Add(label); label.RecordAddition("Bug", authorId, T0.AddMinutes(3.4)); });
        await Step(label, () => { label.RecordRemoval("Bug", authorId, T0.AddMinutes(3.6)); context.BoardItemLabels.Remove(label); });
        await Step(item, () => item.Archive(authorId, T0.AddMinutes(4)));
        await Step(item, () => item.Unarchive(authorId, T0.AddMinutes(5)));
        await Step(item, () => item.Delete(authorId, T0.AddMinutes(6)));
        await Step(item, () => item.Restore(authorId, T0.AddMinutes(7)));
        await Step(item, () => item.MoveToBoard(BoardGroupRef.From(inbox), FractionalIndex.Create("a0"), "OPS-1", 1, authorId, T0.AddMinutes(8)));

        await using (var probe = _db.CreateOwnerContext(SystemTenant()))
        {
            var staged = await probe.Set<MessagingOutboxMessage>().IgnoreQueryFilters()
                .Where(m => m.WorkspaceId == workspace.Id)
                .GroupBy(m => m.MessageName).ToDictionaryAsync(g => g.Key, g => g.Count());
            var expected = facts.GroupBy(f => f.MessageName).ToDictionary(g => g.Key, g => g.Count());
            expected.Should().NotBeEmpty();
            foreach (var (name, count) in expected)
                staged.GetValueOrDefault(name).Should().Be(count, $"'{name}' is staged once per change");
        }

        await using var db = _db.CreateOwnerContext(SystemTenant());
        var recorder = new ItemActivityRecorder(db, NullLogger<ItemActivityRecorder>.Instance,
            new Mock<Notrelix.Application.Features.Automation.Public.ActivityAttribution.IAutomationActivityFacts>().Object);
        var work = new WorkItemActivityFactsAdapter(db);
        foreach (var message in facts.Concat(facts)) await Deliver(recorder, work, message);

        var rows = await db.WorkspaceActivityLogs
            .Where(r => r.SubjectId == item.Id)
            .OrderBy(r => r.OccurredAt)
            .Select(r => new { r.ActivityType, r.ActorUserId, r.Title })
            .ToListAsync();
        rows.Select(r => r.ActivityType).Should().Equal(
            [ItemActivityTypes.Created, ItemActivityTypes.Renamed, ItemActivityTypes.MovedToGroup, ItemActivityTypes.DatesChanged,
             ItemActivityTypes.FieldChanged, ItemActivityTypes.Assigned, ItemActivityTypes.Unassigned, ItemActivityTypes.LabelAdded, ItemActivityTypes.LabelRemoved, ItemActivityTypes.Archived, ItemActivityTypes.Unarchived, ItemActivityTypes.Deleted, ItemActivityTypes.Restored, ItemActivityTypes.MovedToBoard],
            "each fact is one line, in the order it happened, and a second delivery adds nothing");
        rows.Should().OnlyContain(r => r.ActorUserId == authorId);
        rows[2].Title.Should().Be("moved this item from Todo to Done", "the group names are read from Work Management");
        rows[4].Title.Should().Be("set Effort to 5", "the field name is read from Work Management");
        rows[^1].Title.Should().Be("moved this item from Roadmap to Ops", "the board names are read from Work Management");
    }
}
