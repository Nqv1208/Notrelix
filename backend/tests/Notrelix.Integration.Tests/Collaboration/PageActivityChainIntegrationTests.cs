using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.EventMappers.Collaboration;
using Notrelix.Application.EventMappers.Documents;
using Notrelix.Application.Events.Collaboration;
using Notrelix.Application.Events.Documents;
using Notrelix.Application.Features.Collaboration.Activity;
using Notrelix.Domain.Collaboration.Comments;
using Notrelix.Domain.Common;
using Notrelix.Domain.Documents.Pages;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Workspaces.Spaces;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data.Interceptors;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Events;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Infrastructure.Messaging.Consumers.Collaboration;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Collaboration;

/// <summary>
/// UC-DCT-J02, UC-COL-D09 and UC-COL-D02 for a page, on real Postgres: each page change stages its versioned fact
/// once through the outbox (a rename with the old and new title), the Collaboration consumers turn the facts and
/// the page's comment facts into one activity row each, and delivering everything twice adds nothing.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class PageActivityChainIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UtcNow;
    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public PageActivityChainIntegrationTests(PostgresTestContainer db) => _db = db;

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static ICurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private static readonly IReadOnlyList<IIntegrationEventMapper> Mappers =
        [new PageEventMapper(), new CommentEventMapper(), new CollaborationFactEventMapper()];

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

    /// <summary>The integration events the outbox will publish for what an aggregate has raised so far.</summary>
    private static IEnumerable<IIntegrationEvent> FactsOf(IHasDomainEvents aggregate) =>
        aggregate.DomainEvents.SelectMany(e => Mappers.SelectMany(m => m.Map(e))).Select(m => m.IntegrationEvent).ToList();

    private static ConsumeContext<T> Ctx<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    private static Task Deliver(ItemActivityRecorder recorder, IIntegrationEvent message) => message switch
    {
        PageCreatedIntegrationEvent m => new PageCreatedActivityConsumer(recorder).Consume(Ctx(m)),
        PageRenamedIntegrationEvent m => new PageRenamedActivityConsumer(recorder).Consume(Ctx(m)),
        PageMovedIntegrationEvent m => new PageMovedActivityConsumer(recorder).Consume(Ctx(m)),
        PageArchivedIntegrationEvent m => new PageTrashedActivityConsumer(recorder).Consume(Ctx(m)),
        PageRestoredIntegrationEvent m => new PageRestoredActivityConsumer(recorder).Consume(Ctx(m)),
        CommentCreatedIntegrationEvent m => new PageCommentedActivityConsumer(recorder).Consume(Ctx(m)),
        CommentResolvedIntegrationEvent m => new PageCommentResolvedActivityConsumer(recorder).Consume(Ctx(m)),
        _ => Task.CompletedTask,
    };

    [Fact]
    public async Task PageFacts_AreStagedOnce_AndBecomeOneActivityRowEach_EvenWhenDeliveredTwice()
    {
        var accountId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var workspace = Workspace.Create(accountId, authorId, "Activity WS", $"act-{Guid.NewGuid():N}", T0);
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.Workspaces.Add(workspace);
            await seed.SaveChangesAsync();
        }

        var facts = new List<IIntegrationEvent>();
        await using var context = _db.CreateOwnerContext(SystemTenant(), Outbox());
        var parent = Page.Create(accountId, workspace.Id, "Handbook", authorId, T0);
        context.Pages.Add(parent);
        await context.SaveChangesAsync();
        var page = Page.Create(accountId, workspace.Id, "Plan", authorId, T0);
        context.Pages.Add(page);
        facts.AddRange(FactsOf(page));
        await context.SaveChangesAsync();

        page.Rename("Plan v2", authorId, T0.AddMinutes(1));
        facts.AddRange(FactsOf(page));
        await context.SaveChangesAsync();
        page.Move(parent.Id, authorId, T0.AddMinutes(1.5), _ => null);
        facts.AddRange(FactsOf(page));
        await context.SaveChangesAsync();
        page.Archive(authorId, T0.AddMinutes(2));
        facts.AddRange(FactsOf(page));
        await context.SaveChangesAsync();
        page.Unarchive(authorId, T0.AddMinutes(3)); // out of the trash
        facts.AddRange(FactsOf(page));
        await context.SaveChangesAsync();

        var target = ResourceRef.Create(ResourceKind.Create(PageActivityTypes.ResourceKind), page.Id, workspace.Id);
        var comment = Comment.Create(accountId, workspace.Id, target, "Looks good", authorId, T0.AddMinutes(4));
        context.Comments.Add(comment);
        facts.AddRange(FactsOf(comment));
        await context.SaveChangesAsync();
        comment.Resolve(authorId, T0.AddMinutes(5));
        facts.AddRange(FactsOf(comment));
        await context.SaveChangesAsync();
        page.Archive(authorId, T0.AddMinutes(6));
        await context.SaveChangesAsync();
        page.Delete(authorId, T0.AddMinutes(7)); // permanent delete
        await context.SaveChangesAsync();

        await using (var probe = _db.CreateOwnerContext(SystemTenant()))
        {
            var staged = await probe.Set<MessagingOutboxMessage>().IgnoreQueryFilters()
                .Where(m => m.WorkspaceId == workspace.Id)
                .GroupBy(m => m.MessageName).ToDictionaryAsync(g => g.Key, g => g.Count());
            foreach (var name in new[] { "page.renamed", "page.moved", "page.restored", "page.deleted", "comment.created", "comment.resolved" })
                staged.GetValueOrDefault(name).Should().Be(1, $"'{name}' is staged once with its change");
            staged.GetValueOrDefault("page.created").Should().Be(2, "the parent and the page");
            staged.GetValueOrDefault("page.archived").Should().Be(2, "trashed, restored, then trashed again before the delete");
            var renamed = await probe.Set<MessagingOutboxMessage>().IgnoreQueryFilters()
                .SingleAsync(m => m.WorkspaceId == workspace.Id && m.MessageName == "page.renamed");
            renamed.PayloadJson.RootElement.GetRawText().Should().Contain("\"Plan\"").And.Contain("\"Plan v2\"");
        }

        await using var db = _db.CreateOwnerContext(SystemTenant());
        var recorder = new ItemActivityRecorder(db, NullLogger<ItemActivityRecorder>.Instance,
            new Mock<Notrelix.Application.Features.Automation.Public.ActivityAttribution.IAutomationActivityFacts>().Object);
        foreach (var message in facts.Concat(facts)) await Deliver(recorder, message);

        var rows = await db.WorkspaceActivityLogs
            .Where(r => r.ResourceKind == PageActivityTypes.ResourceKind && r.ResourceId == page.Id)
            .OrderBy(r => r.OccurredAt)
            .Select(r => new { r.ActivityType, r.ActorUserId, r.Title })
            .ToListAsync();
        rows.Select(r => r.ActivityType).Should().Equal(
            [PageActivityTypes.Created, PageActivityTypes.Renamed, PageActivityTypes.Moved, PageActivityTypes.Trashed, PageActivityTypes.Restored,
             PageActivityTypes.Commented, PageActivityTypes.CommentResolved],
            "each fact is one line, in the order it happened, and a second delivery adds nothing");
        rows.Should().OnlyContain(r => r.ActorUserId == authorId);
        rows[1].Title.Should().Be("renamed the page from \"Plan\" to \"Plan v2\"");
        rows.Should().NotContain(r => r.Title.Contains("Looks good"), "the comment text stays in the comment");
    }

    [Fact]
    public async Task MovingARootPageToASeededSpace_StagesOnePageSpaceChangedMessage_WithThePinnedFields()
    {
        var accountId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var workspace = Workspace.Create(accountId, authorId, "Space WS", $"spc-{Guid.NewGuid():N}", T0);
        var space = Space.Create(accountId, workspace.Id, "Finance", SpaceVisibility.Private, authorId, T0);
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.Workspaces.Add(workspace);
            await seed.SaveChangesAsync();
            seed.Spaces.Add(space);
            seed.SpacePaths.Add(new Notrelix.Infrastructure.Data.Workspaces.SpacePathRecord(accountId, workspace.Id, space.Id, space.Id, 0));
            await seed.SaveChangesAsync();
        }

        await using var context = _db.CreateOwnerContext(SystemTenant(), Outbox());
        var page = Page.Create(accountId, workspace.Id, "Budget", authorId, T0);
        context.Pages.Add(page);
        await context.SaveChangesAsync();

        page.PlaceInSpace(space.Id, authorId, T0.AddMinutes(1));
        await context.SaveChangesAsync();
        page.PlaceInSpace(space.Id, authorId, T0.AddMinutes(2)); // same Space: no change, no message
        await context.SaveChangesAsync();

        await using var probe = _db.CreateOwnerContext(SystemTenant());
        var staged = await probe.Set<MessagingOutboxMessage>().IgnoreQueryFilters()
            .Where(m => m.WorkspaceId == workspace.Id && m.MessageName == "page.space-changed")
            .ToListAsync();
        var message = staged.Should().ContainSingle("a Space change is announced once").Subject;
        var payload = message.PayloadJson.RootElement;
        payload.GetProperty("pageId").GetGuid().Should().Be(page.Id);
        payload.GetProperty("oldSpaceId").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        payload.GetProperty("newSpaceId").GetGuid().Should().Be(space.Id);
        payload.GetProperty("accountId").GetGuid().Should().Be(accountId);
        payload.GetProperty("workspaceId").GetGuid().Should().Be(workspace.Id);
        payload.GetProperty("actorUserId").GetGuid().Should().Be(authorId);
    }
}
