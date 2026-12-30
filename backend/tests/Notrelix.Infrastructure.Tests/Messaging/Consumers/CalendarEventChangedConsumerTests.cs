using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Common.Context;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Application.Features.Workspaces.Public.Settings;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Infrastructure.CrossContext.Integrations.WorkManagement;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Projections.Search;
using Notrelix.Infrastructure.Messaging.Consumers.WorkManagement;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Infrastructure.Tests.Messaging.Consumers;

/// <summary>
/// A calendar fact reaches Work Management: a "changed" fact gives the item the provider's title and date, attributed to the person
/// who connected the calendar; a "deleted" fact, a fact for another workspace, an archived item or a fact with nobody to attribute
/// it to changes nothing; a value the item cannot hold is left out and the other is kept.
/// </summary>
public sealed class CalendarEventChangedConsumerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Workspace = Guid.CreateVersion7();
    private static readonly Guid Owner = Guid.CreateVersion7();
    private static readonly Guid Binder = Guid.CreateVersion7();

    private static BoardItem NewItem(ApplicationDbContext db, DateTimeOffset? start = null, DateTimeOffset? due = null)
    {
        var item = BoardItem.CreateRoot(
            Account, Workspace, Guid.CreateVersion7(), Guid.CreateVersion7(), "Ship it", Notrelix.Domain.SharedKernel.Ordering.FractionalIndex.Create("a0"),
            Owner, Now.AddDays(-2), startedAt: start, dueAt: due);
        db.BoardItems.Add(item);
        return item;
    }

    private static CalendarEventChangedConsumer Consumer(ApplicationDbContext db) =>
        new(new ApplyCalendarChangeUseCase(db, FakeDateTimeProvider.WithFixedTime(Now)), NullLogger<CalendarEventChangedConsumer>.Instance);

    private static ConsumeContext<CalendarEventChangedV1> Fact(
        Guid itemId, string change = "changed", string? title = "Ship it on Friday", DateTime? due = null, Guid? actor = null,
        Guid? workspace = null, string kind = "work-management.board-item") =>
        Context(new CalendarEventChangedV1(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "evt-1", kind, itemId, change, title, due, Account, workspace ?? Workspace,
            Now, Guid.CreateVersion7(), ActorUserId: actor ?? Binder));

    [Fact]
    public async Task AChangedFact_GivesTheItemTheProviderTitleAndDate_AndNamesTheBinder()
    {
        await using var db = CreateDb();
        var item = NewItem(db);
        await db.SaveChangesAsync();
        var before = item.Version;

        await Consumer(db).Consume(Fact(item.Id, due: new DateTime(2026, 12, 18)));
        await db.SaveChangesAsync();

        var saved = await db.BoardItems.SingleAsync(i => i.Id == item.Id);
        saved.Name.Should().Be("Ship it on Friday");
        saved.DueAt.Should().Be(new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero), "17:00 on the workspace's clock");
        saved.Version.Should().BeGreaterThan(before);
        saved.UpdatedBy.Should().Be(Binder);
    }

    [Fact]
    public async Task ARepeatedFact_ChangesNothingMore()
    {
        await using var db = CreateDb();
        var item = NewItem(db);
        await db.SaveChangesAsync();
        var consumer = Consumer(db);

        await consumer.Consume(Fact(item.Id, due: new DateTime(2026, 12, 18)));
        var after = item.Version;
        await consumer.Consume(Fact(item.Id, due: new DateTime(2026, 12, 18)));

        item.Version.Should().Be(after);
    }

    [Fact]
    public async Task ADeletedFact_LeavesTheItemAsItIs()
    {
        await using var db = CreateDb();
        var item = NewItem(db);
        await db.SaveChangesAsync();
        var before = item.Version;

        await Consumer(db).Consume(Fact(item.Id, change: "deleted", title: null));

        item.Name.Should().Be("Ship it");
        item.Version.Should().Be(before);
    }

    [Fact]
    public async Task AFactForAnotherWorkspaceAnArchivedItemOrAnotherKind_ChangesNothing()
    {
        await using var db = CreateDb();
        var item = NewItem(db);
        var archived = NewItem(db);
        archived.Archive(Owner, Now);
        await db.SaveChangesAsync();
        var before = item.Version;

        await Consumer(db).Consume(Fact(item.Id, workspace: Guid.CreateVersion7()));
        await Consumer(db).Consume(Fact(archived.Id));
        await Consumer(db).Consume(Fact(item.Id, kind: "documents.page"));

        item.Name.Should().Be("Ship it");
        item.Version.Should().Be(before);
        archived.Name.Should().Be("Ship it");
    }

    [Fact]
    public async Task ADueDateBeforeTheStart_IsLeftOut_AndTheTitleIsKept()
    {
        await using var db = CreateDb();
        var item = NewItem(db, start: new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero));
        await db.SaveChangesAsync();

        await Consumer(db).Consume(Fact(item.Id, due: new DateTime(2026, 12, 10)));

        item.Name.Should().Be("Ship it on Friday");
        item.DueAt.Should().BeNull("the date before the start is not taken");
    }

    [Fact]
    public async Task AnOverLongTitle_IsLeftOut_AndTheDateIsKept()
    {
        await using var db = CreateDb();
        var item = NewItem(db);
        await db.SaveChangesAsync();

        await Consumer(db).Consume(Fact(item.Id, title: new string('x', 501), due: new DateTime(2026, 12, 18)));

        item.Name.Should().Be("Ship it");
        item.DueAt.Should().Be(new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task AnItemAlreadyDueThatDay_KeepsItsTime_AndATimedEventIsReadOnTheWorkspacesClock()
    {
        await using var db = CreateDb();
        // 06:00 on 5 January in Viet Nam is still 4 January in UTC.
        var due = new DateTimeOffset(2027, 1, 4, 23, 0, 0, TimeSpan.Zero);
        var item = NewItem(db, due: due);
        await db.SaveChangesAsync();

        await Consumer(db).Consume(Fact(item.Id, due: new DateTime(2027, 1, 5)));
        item.DueAt.Should().Be(due);

        await Consumer(db).Consume(Fact(item.Id, due: new DateTime(2027, 1, 6, 22, 0, 0, DateTimeKind.Utc)));
        item.DueAt.Should().Be(new DateTimeOffset(2027, 1, 7, 10, 0, 0, TimeSpan.Zero), "22:00 UTC is the 7th there");
    }

    [Theory]
    [InlineData("Asia/Ho_Chi_Minh", 4, 23, 5)]
    [InlineData("America/New_York", 5, 2, 4)]
    public async Task TheCalendarPush_TakesTheDueDayOnTheWorkspacesClock(string zone, int utcDay, int utcHour, int expected)
    {
        await using var db = CreateDb();
        var item = NewItem(db, due: new DateTimeOffset(2027, 1, utcDay, utcHour, 0, 0, TimeSpan.Zero));
        await db.SaveChangesAsync();
        var zones = Mock.Of<IWorkspaceTimeZoneFacts>(z => z.GetAsync(Workspace, It.IsAny<CancellationToken>()) == Task.FromResult(zone));

        var facts = await new WorkItemCalendarFactsAdapter(db, zones).FindAsync(Workspace, item.Id, CancellationToken.None);

        facts!.DueDay.Should().Be(new DateOnly(2027, 1, expected));
    }

    [Fact]
    public async Task AFactNamingNobody_ChangesNothing()
    {
        await using var db = CreateDb();
        var item = NewItem(db);
        await db.SaveChangesAsync();
        var fact = new CalendarEventChangedV1(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "evt-1", "work-management.board-item", item.Id, "changed", "Other", null,
            Account, Workspace, Now, Guid.CreateVersion7());

        await Consumer(db).Consume(Context(fact));

        item.Name.Should().Be("Ship it");
    }

    private static ConsumeContext<T> Context<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context.Object;
    }

    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"Notrelix-calendar-fact-{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;
        var tenant = new Mock<ICurrentTenantContext>();
        tenant.SetupGet(t => t.IsSystemContext).Returns(true);
        return new TestApplicationDbContext(options, tenant.Object);
    }

    private sealed class TestApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ICurrentTenantContext tenant)
        : ApplicationDbContext(options, tenant)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<CustomRole>().Ignore(x => x.Permissions);
            modelBuilder.Entity<SearchDocumentRecord>().Ignore(x => x.SearchVector);
        }
    }
}
