using System.Text.Json;
using Microsoft.Extensions.Options;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Calendar.Processing;
using Notrelix.Application.Features.Integrations.Calendar.Queries.ListItemCalendarLinks;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Sync;
using Notrelix.Domain.SharedKernel;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>
/// UC-INT-H03 to H07 on the application role with row-level security enforced: a calendar sync reads a scripted provider (no real
/// call), reconciles page by page, and stores links, events, conflicts and the read position under the workspace tenant.
/// Proves the backfill and the later incremental read, a run that stops mid-batch and resumes without losing or repeating an event,
/// the conflict rule (Notrelix keeps its value), a provider removal (the link is marked and kept), the closed failure codes, that no
/// token reaches the binding, and that another workspace sees none of it.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class CalendarSyncAppRoleTests : IAsyncLifetime
{
    private const string AccessToken = "ya29.calendar-secret-token";
    private const string Kind = "work-management.board-item";

    private readonly AppRoleTestContainer _fixture;
    private AppRoleTenant _a = null!;
    private AppRoleTenant _b = null!;
    private Guid _connectionId;

    public CalendarSyncAppRoleTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetAsync();
        _a = await AppRoleTenants.SeedAsync(_fixture, "cal-sync-a@example.com", "Aaa", "hash");
        _b = await AppRoleTenants.SeedAsync(_fixture, "cal-sync-b@example.com", "Bbb", "hash");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static FakeCurrentTenantContext Tenant(AppRoleTenant t)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(t.AccountId, t.WorkspaceId, t.User.Id);
        return tenant;
    }

    private static FakeCurrentTenantContext System()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    /// <summary>A binding with its Active connection and secret version; the sync run is already begun on it.</summary>
    private async Task<(Guid IntegrationId, Guid RunId)> SeedBindingAsync(CalendarSyncDirection direction, Guid? connectionId = null)
    {
        var now = DateTimeOffset.UtcNow;
        await using var db = _fixture.CreateOwnerContext(System());
        Guid connection;
        if (connectionId is null)
        {
            var created = IntegrationConnection.Create(_a.AccountId, _a.WorkspaceId, IntegrationProvider.Google, _a.User.Id, now);
            var reference = SecretRef.Create(Guid.NewGuid().ToString());
            created.RotateSecret("1", reference, _a.User.Id, now);
            db.IntegrationConnections.Add(created);
            db.IntegrationSecretVersions.Add(IntegrationSecretVersion.Create(created.Id, "1", reference, now));
            connection = created.Id;
            _connectionId = created.Id;
        }
        else
        {
            connection = connectionId.Value;
        }

        var binding = CalendarIntegration.Create(
            _a.AccountId, _a.WorkspaceId, connection, $"path-{Guid.NewGuid():N}", CalendarProvider.Google, direction, _a.User.Id, now, "primary");
        var run = Guid.NewGuid();
        binding.TryBeginSync(run, now, TimeSpan.FromMinutes(10));
        db.CalendarIntegrations.Add(binding);
        await db.SaveChangesAsync();
        return (binding.Id, run);
    }

    private async Task StartRunAsync(Guid integrationId, Guid runId)
    {
        await using var db = _fixture.CreateOwnerContext(System());
        var binding = await db.CalendarIntegrations.SingleAsync(b => b.Id == integrationId);
        binding.TryBeginSync(runId, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(10));
        await db.SaveChangesAsync();
    }

    private async Task<CalendarSyncOutcome> RunAsync(Guid integrationId, Guid runId, FakeProvider provider, IntegrationEventCollector events)
    {
        var tenant = Tenant(_a);
        await using var db = _fixture.CreateAppContext(tenant);
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyAsync(default);

        var secrets = new Moq.Mock<IIntegrationSecretStore>();
        secrets.Setup(s => s.ReadAsync(Moq.It.IsAny<string>(), Moq.It.IsAny<CancellationToken>()))
            .ReturnsAsync(JsonSerializer.Serialize(new { accessToken = AccessToken, refreshToken = "r" }));
        var useCase = new CalendarSyncUseCase(
            db, secrets.Object, provider, events, FakeDateTimeProvider.WithFixedTime(DateTimeOffset.UtcNow));

        var outcome = await useCase.RunAsync(integrationId, runId, default);
        await tx.CommitAsync();
        return outcome;
    }

    private static ProviderCalendarEvent Ev(string id, Guid item, string etag, string title, DateTime? due = null, bool deleted = false) =>
        new(id, etag, deleted, title, due ?? new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc), Kind, item);

    private async Task<CalendarIntegration> ReadBindingAsync(Guid id)
    {
        await using var db = _fixture.CreateOwnerContext(System());
        return await db.CalendarIntegrations.AsNoTracking().Include(b => b.EventLinks).SingleAsync(b => b.Id == id);
    }

    private static IReadOnlyList<CalendarEventChangedV1> Facts(IntegrationEventCollector events) =>
        events.CapturePending().Events.OfType<CalendarEventChangedV1>().ToList();

    [Fact]
    public async Task Backfill_ReadsEveryPage_LinksTheItems_AndPublishesOneFactEach_ThenALaterReadChangesNothing()
    {
        var (id, run) = await SeedBindingAsync(CalendarSyncDirection.Pull);
        var item1 = Guid.NewGuid();
        var item2 = Guid.NewGuid();
        var provider = new FakeProvider(
            new Page([Ev("e1", item1, "1", "One")], "p2", null),
            new Page([Ev("e2", item2, "1", "Two"), new("other", "1", false, "Not ours", null, null, null)], null, "sync-1"));
        var events = new IntegrationEventCollector();

        (await RunAsync(id, run, provider, events)).Should().Be(CalendarSyncOutcome.Completed);

        var binding = await ReadBindingAsync(id);
        binding.SyncStatus.Should().Be(SyncStatus.Completed);
        binding.LastSyncEventCount.Should().Be(2, "only events created for a Notrelix item are linked");
        binding.EventLinks.Select(l => l.InternalEventId).Should().BeEquivalentTo([item1, item2]);
        Facts(events).Should().HaveCount(2).And.OnlyContain(f => f.Change == "changed" && f.ItemKind == Kind);
        provider.Cursors.Should().Equal(null, new ProviderEventCursor("p2", null));
        provider.TokensSeen.Should().OnlyContain(t => t == AccessToken);

        await using (var owner = _fixture.CreateOwnerContext(System()))
        {
            var cursor = await owner.IntegrationSyncCursors.AsNoTracking().SingleAsync(c => c.ConnectionId == _connectionId);
            cursor.Cursor.Value.Should().Contain("sync-1", "the final page's change token is the position").And.NotContain("p2");
        }

        // The next run reads only what changed: the same events again with the same revisions change nothing and publish nothing.
        var run2 = Guid.NewGuid();
        await StartRunAsync(id, run2);
        var again = new FakeProvider(new Page([Ev("e1", item1, "1", "One"), Ev("e2", item2, "1", "Two")], null, "sync-2"));
        var events2 = new IntegrationEventCollector();
        (await RunAsync(id, run2, again, events2)).Should().Be(CalendarSyncOutcome.Completed);

        again.Cursors.Should().ContainSingle().Which.Should().Be(new ProviderEventCursor(null, "sync-1"));
        (await ReadBindingAsync(id)).EventLinks.Should().HaveCount(2, "no event is duplicated");
        Facts(events2).Should().BeEmpty("nothing changed");
    }

    [Fact]
    public async Task ARunThatStopsMidBatch_ResumesFromTheLastSavedPosition_WithoutLosingOrRepeatingAnEvent()
    {
        var (id, run) = await SeedBindingAsync(CalendarSyncDirection.Pull);
        var items = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToArray();
        var broken = new FakeProvider(
            new Page([Ev("e0", items[0], "1", "Zero")], "p2", null),
            Page.Failing(ProviderOutcome.Retryable));

        (await RunAsync(id, run, broken, new IntegrationEventCollector())).Should().Be(CalendarSyncOutcome.Failed);

        var failed = await ReadBindingAsync(id);
        failed.SyncStatus.Should().Be(SyncStatus.Failed);
        failed.LastSyncErrorCode.Should().Be(CalendarSyncUseCase.ProviderUnavailable);
        failed.EventLinks.Should().ContainSingle("the first page was saved before the failure");

        var run2 = Guid.NewGuid();
        await StartRunAsync(id, run2);
        var resume = new FakeProvider(new Page([Ev("e1", items[1], "1", "One"), Ev("e2", items[2], "1", "Two")], null, "sync-1"));
        (await RunAsync(id, run2, resume, new IntegrationEventCollector())).Should().Be(CalendarSyncOutcome.Completed);

        resume.Cursors.Should().ContainSingle().Which.Should().Be(new ProviderEventCursor("p2", null), "the read continues from the saved page");
        (await ReadBindingAsync(id)).EventLinks.Select(l => l.InternalEventId).Should().BeEquivalentTo(items);
    }

    [Fact]
    public async Task OnABothBinding_ADifferingProviderCopy_IsRecordedAsAConflict_AndTheHeldValueStays()
    {
        var (id, run) = await SeedBindingAsync(CalendarSyncDirection.Both);
        var item = Guid.NewGuid();
        var first = new FakeProvider(new Page([Ev("e1", item, "1", "Close books")], null, "s1"));
        var events = new IntegrationEventCollector();
        await RunAsync(id, run, first, events);
        Facts(events).Should().BeEmpty("on a Both binding Notrelix holds the value; the provider copy is not applied");

        var run2 = Guid.NewGuid();
        await StartRunAsync(id, run2);
        var drift = new FakeProvider(new Page([Ev("e1", item, "2", "Renamed at the provider", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc))], null, "s2"));
        var events2 = new IntegrationEventCollector();
        await RunAsync(id, run2, drift, events2);

        var binding = await ReadBindingAsync(id);
        var link = binding.EventLinks.Single();
        link.ConflictDetectedAt.Should().NotBeNull();
        link.ConflictProviderTitle.Should().Be("Renamed at the provider");
        link.ConflictProviderDueDate.Should().Be(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        Facts(events2).Should().BeEmpty("the Notrelix value stays");
        await using var owner = _fixture.CreateOwnerContext(System());
        (await owner.CalendarEvents.AsNoTracking().SingleAsync(e => e.IntegrationId == id)).SyncHash
            .Should().Be(CalendarSyncFingerprint.Create("Close books", new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc)));

        // The provider copy comes back to the held value (a new revision, identical content): not a conflict any more.
        var run3 = Guid.NewGuid();
        await StartRunAsync(id, run3);
        await RunAsync(id, run3, new FakeProvider(new Page([Ev("e1", item, "3", "Close books")], null, "s3")), new IntegrationEventCollector());
        (await ReadBindingAsync(id)).EventLinks.Single().ConflictDetectedAt.Should().BeNull();
    }

    [Fact]
    public async Task AProviderRemoval_MarksTheLinkAndPublishesADeletedFact_WithoutDeletingAnything()
    {
        var (id, run) = await SeedBindingAsync(CalendarSyncDirection.Pull);
        var item = Guid.NewGuid();
        await RunAsync(id, run, new FakeProvider(new Page([Ev("e1", item, "1", "One")], null, "s1")), new IntegrationEventCollector());

        var run2 = Guid.NewGuid();
        await StartRunAsync(id, run2);
        var events = new IntegrationEventCollector();
        await RunAsync(id, run2, new FakeProvider(new Page([new("e1", null, true, null, null, null, null)], null, "s2")), events);

        var link = (await ReadBindingAsync(id)).EventLinks.Single();
        link.InternalEventId.Should().Be(item, "the link stays as history");
        link.ProviderDeletedAt.Should().NotBeNull();
        var fact = Facts(events).Should().ContainSingle().Subject;
        fact.Change.Should().Be("deleted");
        fact.ItemId.Should().Be(item);
        fact.Title.Should().BeNull();
    }

    [Theory]
    [InlineData(ProviderOutcome.AuthorizationFailed, CalendarSyncUseCase.AuthorizationFailed)]
    [InlineData(ProviderOutcome.Terminal, CalendarSyncUseCase.ProviderRejected)]
    public async Task AProviderFailure_IsAShortCodeOnTheBinding_NeverProviderTextOrAToken(ProviderOutcome outcome, string code)
    {
        var (id, run) = await SeedBindingAsync(CalendarSyncDirection.Pull);

        (await RunAsync(id, run, new FakeProvider(Page.Failing(outcome)), new IntegrationEventCollector())).Should().Be(CalendarSyncOutcome.Failed);

        var binding = await ReadBindingAsync(id);
        binding.LastSyncErrorCode.Should().Be(code);
        JsonSerializer.Serialize(new { binding.LastSyncErrorCode, binding.SyncStatus }).Should().NotContain(AccessToken);
    }

    [Fact]
    public async Task ARateLimitedRead_RecordsTheWait()
    {
        var (id, run) = await SeedBindingAsync(CalendarSyncDirection.Pull);

        await RunAsync(id, run, new FakeProvider(Page.Failing(ProviderOutcome.RateLimited, TimeSpan.FromMinutes(5))), new IntegrationEventCollector());

        var binding = await ReadBindingAsync(id);
        binding.LastSyncErrorCode.Should().Be(CalendarSyncUseCase.RateLimited);
        binding.SyncRetryAfter.Should().BeAfter(DateTimeOffset.UtcNow.AddMinutes(4));
    }

    [Fact]
    public async Task AnExpiredChangeToken_StartsTheReadAgainFromTheBeginning()
    {
        var (id, run) = await SeedBindingAsync(CalendarSyncDirection.Pull);
        await RunAsync(id, run, new FakeProvider(new Page([], null, "old-token")), new IntegrationEventCollector());

        var run2 = Guid.NewGuid();
        await StartRunAsync(id, run2);
        var provider = new FakeProvider(Page.Expired(), new Page([Ev("e1", Guid.NewGuid(), "1", "One")], null, "fresh"));
        (await RunAsync(id, run2, provider, new IntegrationEventCollector())).Should().Be(CalendarSyncOutcome.Completed);

        provider.Cursors.Should().Equal(new ProviderEventCursor(null, "old-token"), null);
    }

    [Fact]
    public async Task ARepeatedOrStaleMessage_ForARunThatDoesNotHoldTheBinding_DoesNothing()
    {
        var (id, _) = await SeedBindingAsync(CalendarSyncDirection.Pull);
        var provider = new FakeProvider(new Page([Ev("e1", Guid.NewGuid(), "1", "One")], null, "s"));

        (await RunAsync(id, Guid.NewGuid(), provider, new IntegrationEventCollector())).Should().Be(CalendarSyncOutcome.Ignored);

        provider.Cursors.Should().BeEmpty("the provider was not called");
    }

    [Fact]
    public async Task AnotherWorkspace_SeesNoBindingLinkOrPosition()
    {
        var (id, run) = await SeedBindingAsync(CalendarSyncDirection.Pull);
        await RunAsync(id, run, new FakeProvider(new Page([Ev("e1", Guid.NewGuid(), "1", "One")], null, "s")), new IntegrationEventCollector());

        var tenant = Tenant(_b);
        await using var db = _fixture.CreateAppContext(tenant);
        var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
        await using var tx = await db.Database.BeginTransactionAsync();
        await rls.ApplyAsync(default);

        (await db.CalendarIntegrations.AsNoTracking().AnyAsync()).Should().BeFalse();
        (await db.CalendarEventLinks.AsNoTracking().AnyAsync()).Should().BeFalse();
        (await db.CalendarEvents.AsNoTracking().AnyAsync()).Should().BeFalse();
        (await db.IntegrationSyncCursors.AsNoTracking().AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task TheItemLinkRead_ShowsTheLinkAndItsConflictToTheOwnWorkspaceOnly()
    {
        var (id, run) = await SeedBindingAsync(CalendarSyncDirection.Both);
        var item = Guid.NewGuid();
        await RunAsync(id, run, new FakeProvider(new Page([Ev("e1", item, "1", "Close books")], null, "s1")), new IntegrationEventCollector());
        var run2 = Guid.NewGuid();
        await StartRunAsync(id, run2);
        await RunAsync(id, run2, new FakeProvider(new Page([Ev("e1", item, "2", "Renamed at the provider")], null, "s2")), new IntegrationEventCollector());

        async Task<IReadOnlyList<Notrelix.Application.Features.Integrations.Calendar.DTOs.CalendarItemLinkDto>> ReadAsync(AppRoleTenant who, Guid workspaceId, Guid itemId)
        {
            var tenant = Tenant(who);
            await using var db = _fixture.CreateAppContext(tenant);
            var rls = new RlsSessionContext(db, Options.Create(new RlsOptions { SetSessionContext = true }), tenant);
            await using var tx = await db.Database.BeginTransactionAsync();
            await rls.ApplyAsync(default);
            var handler = new ListItemCalendarLinksQueryHandler(db);
            return (await handler.Handle(new ListItemCalendarLinksQuery(workspaceId, itemId), default)).Data!;
        }

        var own = await ReadAsync(_a, _a.WorkspaceId, item);
        var link = own.Should().ContainSingle().Subject;
        link.IntegrationId.Should().Be(id);
        link.ProviderDeleted.Should().BeFalse();
        link.Conflict!.ProviderTitle.Should().Be("Renamed at the provider");

        (await ReadAsync(_a, _a.WorkspaceId, Guid.NewGuid())).Should().BeEmpty("an item no binding holds has no link");
        (await ReadAsync(_b, _b.WorkspaceId, item)).Should().BeEmpty("another workspace sees nothing, even when it names the item");
        (await ReadAsync(_b, _a.WorkspaceId, item)).Should().BeEmpty("a workspace id that is not the caller's still reads nothing under row-level security");
    }

    private sealed record Page(IReadOnlyList<ProviderCalendarEvent> Events, string? NextPage, string? NextSync)
    {
        public ProviderOutcome Outcome { get; init; } = ProviderOutcome.Success;
        public TimeSpan? RetryAfter { get; init; }
        public bool CursorExpired { get; init; }

        public static Page Failing(ProviderOutcome outcome, TimeSpan? retryAfter = null) => new([], null, null) { Outcome = outcome, RetryAfter = retryAfter };
        public static Page Expired() => new([], null, null) { Outcome = ProviderOutcome.Terminal, CursorExpired = true };
    }

    /// <summary>A scripted provider: it answers the pages in order and records the position and token each read carried.</summary>
    private sealed class FakeProvider(params Page[] pages) : ICalendarProviderClient
    {
        private int _next;
        public List<ProviderEventCursor?> Cursors { get; } = [];
        public List<string> TokensSeen { get; } = [];

        public Task<ProviderCalendarResult<IReadOnlyList<ProviderCalendar>>> ListCalendarsAsync(
            IntegrationProvider provider, string accessToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ProviderCalendarResult<ProviderEventPage>> ListEventsAsync(
            IntegrationProvider provider, string accessToken, string calendarId, ProviderEventCursor? cursor, CancellationToken cancellationToken)
        {
            Cursors.Add(cursor);
            TokensSeen.Add(accessToken);
            var page = pages[_next++];
            return Task.FromResult(page.Outcome == ProviderOutcome.Success
                ? new ProviderCalendarResult<ProviderEventPage>(ProviderOutcome.Success, new ProviderEventPage(page.Events, page.NextPage, page.NextSync))
                : new ProviderCalendarResult<ProviderEventPage>(page.Outcome, null, page.RetryAfter, page.CursorExpired));
        }
    }
}
