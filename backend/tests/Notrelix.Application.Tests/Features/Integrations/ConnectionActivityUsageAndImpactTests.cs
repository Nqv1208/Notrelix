using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Automation.Public.ConnectionUsage;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections.Queries.GetConnectionUsedBy;
using Notrelix.Application.Features.Integrations.Connections.Queries.GetIntegrationDisconnectImpact;
using Notrelix.Application.Features.Integrations.Connections.Queries.ListConnectionActivity;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;

namespace Notrelix.Application.Tests.Features.Integrations;

public sealed class ConnectionActivityUsageAndImpactTests : IDisposable
{
    private static readonly Guid WorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid OtherWorkspaceId = Guid.Parse("99999999-2222-3333-4444-555555555555");
    private static readonly Guid AccountId = Guid.Parse("66666666-7777-8888-9999-000000000000");
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly Guid RunnerId = Guid.Parse("bbbbbbbb-cccc-dddd-eeee-ffffffffffff");
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TestIntegrationDbContext _context;
    private readonly FakeActivityReader _activity = new();
    private readonly FakeAutomationConnectionUsage _usage = new();

    public ConnectionActivityUsageAndImpactTests()
    {
        var options = new DbContextOptionsBuilder<TestIntegrationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new TestIntegrationDbContext(options);
    }

    public void Dispose() => _context.Dispose();

    private IntegrationConnection AddWebhook(Guid workspaceId, IntegrationConnectionStatus? status = null)
    {
        var connection = IntegrationConnection.Create(
            AccountId, workspaceId, IntegrationProvider.Webhook, UserId, Now, targetUrl: "https://hooks.example.test/inbox");
        _context.IntegrationConnections.Add(connection);
        _context.SaveChanges();
        if (status == IntegrationConnectionStatus.Revoked)
        {
            connection.Disconnect(UserId, Now.AddMinutes(1));
            _context.SaveChanges();
        }
        return connection;
    }

    private static IntegrationActivityEntryDto Entry(int minute) =>
        new(Guid.CreateVersion7(), "IntegrationProviderGrantRevoked", "Succeeded", "Info", Now.AddMinutes(minute));

    private ListConnectionActivityQueryHandler ActivityHandler() => new(_context, _activity);
    private GetConnectionUsedByQueryHandler UsedByHandler() => new(_context, _usage);
    private GetIntegrationDisconnectImpactQueryHandler ImpactHandler() => new(_context, _usage);

    [Fact]
    public async Task Activity_IsNewestFirst_AndPagesWithACursor()
    {
        var connection = AddWebhook(WorkspaceId);
        var rows = new[] { Entry(3), Entry(2), Entry(1) };
        _activity.Rows = rows;

        var first = await ActivityHandler().Handle(new ListConnectionActivityQuery(WorkspaceId, connection.Id, null, 2), default);

        first.Data!.Items.Should().HaveCount(2);
        first.Data.Items[0].Id.Should().Be(rows[0].Id);
        first.Data.NextCursor.Should().NotBeNull();

        var second = await ActivityHandler().Handle(
            new ListConnectionActivityQuery(WorkspaceId, connection.Id, first.Data.NextCursor, 2), default);

        second.Data!.Items.Should().ContainSingle().Which.Id.Should().Be(rows[2].Id);
        second.Data.NextCursor.Should().BeNull();
        _activity.LastAfterId.Should().NotBeNull("the second page continues after the first page's last row");
    }

    [Fact]
    public async Task Activity_OfAnotherWorkspace_IsNotFound()
    {
        var connection = AddWebhook(OtherWorkspaceId);

        var act = () => ActivityHandler().Handle(new ListConnectionActivityQuery(WorkspaceId, connection.Id, null, null), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Activity_OfAMadeUpId_IsNotFound()
    {
        var act = () => ActivityHandler().Handle(new ListConnectionActivityQuery(WorkspaceId, Guid.CreateVersion7(), null, null), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Activity_OfADisconnectedConnection_StaysReadable_BecauseHistoryOutlivesIt()
    {
        var connection = AddWebhook(WorkspaceId, IntegrationConnectionStatus.Revoked);
        _activity.Rows = [Entry(5)];

        var result = await ActivityHandler().Handle(new ListConnectionActivityQuery(WorkspaceId, connection.Id, null, null), default);

        result.Data!.Items.Should().ContainSingle();
    }

    [Fact]
    public void Activity_RefusesAMalformedCursorAndAnOutOfRangeLimit()
    {
        var validator = new ListConnectionActivityQueryValidator();
        var id = Guid.NewGuid();

        validator.Validate(new ListConnectionActivityQuery(id, id, "not a cursor!!", null)).IsValid.Should().BeFalse();
        validator.Validate(new ListConnectionActivityQuery(id, id, null, 500)).IsValid.Should().BeFalse();
        validator.Validate(new ListConnectionActivityQuery(id, id, null, 50)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Activity_DtoCarriesNoSecretTokenPayloadOrMetadata()
    {
        var members = typeof(IntegrationActivityEntryDto)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .ToList();

        members.Should().Equal("Id", "Action", "Outcome", "Severity", "OccurredAt");
    }

    [Fact]
    public async Task UsedBy_ListsTheRulesThePortReturns_WithScopeStatusAndRunner()
    {
        var connection = AddWebhook(WorkspaceId);
        var boardId = Guid.NewGuid();
        _usage.Rules =
        [
            new AutomationRuleUsingConnection(Guid.NewGuid(), "Notify sales", null, true, RunnerId, 2),
            new AutomationRuleUsingConnection(Guid.NewGuid(), "Board hook", boardId, false, UserId, 0),
        ];

        var result = await UsedByHandler().Handle(new GetConnectionUsedByQuery(WorkspaceId, connection.Id), default);

        result.Data!.Rules.Should().HaveCount(2);
        var workspaceRule = result.Data.Rules.Single(r => r.Name == "Notify sales");
        workspaceRule.Scope.Should().Be("workspace");
        workspaceRule.Status.Should().Be("enabled");
        workspaceRule.RunnerUserId.Should().Be(RunnerId);
        workspaceRule.QueuedRuns.Should().Be(2);
        var boardRule = result.Data.Rules.Single(r => r.Name == "Board hook");
        boardRule.Scope.Should().Be("board");
        boardRule.BoardId.Should().Be(boardId);
        boardRule.Status.Should().Be("disabled");
        _usage.LastWorkspaceId.Should().Be(WorkspaceId);
    }

    [Fact]
    public async Task UsedBy_OfAnotherWorkspace_IsNotFound()
    {
        var connection = AddWebhook(OtherWorkspaceId);

        var act = () => UsedByHandler().Handle(new GetConnectionUsedByQuery(WorkspaceId, connection.Id), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task DisconnectImpact_CountsWhatStops_AndWhatStays()
    {
        var connection = AddWebhook(WorkspaceId);
        var boardA = Guid.NewGuid();
        _usage.Rules =
        [
            new AutomationRuleUsingConnection(Guid.NewGuid(), "A", boardA, true, RunnerId, 3),
            new AutomationRuleUsingConnection(Guid.NewGuid(), "B", boardA, true, RunnerId, 1),
            new AutomationRuleUsingConnection(Guid.NewGuid(), "C", null, false, UserId, 0),
        ];
        _context.OutboundDeliveryLog.Add(OutboundDeliveryLogEntry.Create(Guid.NewGuid(), AccountId, WorkspaceId, connection.Id, "item.created", Now));
        var sent = OutboundDeliveryLogEntry.Create(Guid.NewGuid(), AccountId, WorkspaceId, connection.Id, "item.moved", Now);
        sent.RecordDelivered(200, Now);
        _context.OutboundDeliveryLog.Add(sent);
        var calendar = CalendarIntegration.Create(
            AccountId, WorkspaceId, connection.Id, "hooks/a", CalendarProvider.Google, CalendarSyncDirection.Push, UserId, Now);
        _context.CalendarIntegrations.Add(calendar);
        _context.SaveChanges();
        _context.CalendarEventLinks.Add(CalendarEventLink.Create(calendar.Id, Guid.NewGuid(), "external-1"));
        _context.CalendarEventLinks.Add(CalendarEventLink.Create(calendar.Id, Guid.NewGuid(), "external-2"));
        _context.SaveChanges();

        var result = await ImpactHandler().Handle(new GetIntegrationDisconnectImpactQuery(WorkspaceId, connection.Id), default);

        var impact = result.Data!;
        impact.RulesThatStop.Should().Be(2, "only enabled rules stop");
        impact.BoardsAffected.Should().Be(1, "both stopping rules sit on one board");
        impact.QueuedRunsThatStop.Should().Be(4, "queued runs of the rules that stop");
        impact.HeldDeliveries.Should().Be(1, "a pending delivery is held; a sent one is history");
        impact.LinksThatStay.Should().Be(2, "created calendar links are kept after a disconnect");
        impact.Rules.Should().HaveCount(3);
    }

    [Fact]
    public async Task DisconnectImpact_OfAnotherWorkspace_IsNotFound()
    {
        var connection = AddWebhook(OtherWorkspaceId);

        var act = () => ImpactHandler().Handle(new GetIntegrationDisconnectImpactQuery(WorkspaceId, connection.Id), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task DisconnectImpact_OfARevokedConnection_IsNotFound()
    {
        var connection = AddWebhook(WorkspaceId, IntegrationConnectionStatus.Revoked);

        var act = () => ImpactHandler().Handle(new GetIntegrationDisconnectImpactQuery(WorkspaceId, connection.Id), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public void UsedByAndImpact_SerializeWithoutSecretOrTokenMarkers()
    {
        var rule = new ConnectionRuleUsageDto(Guid.NewGuid(), "Rule", "workspace", null, "enabled", RunnerId, 0);
        var json = JsonSerializer.Serialize(new IntegrationDisconnectImpactDto(1, 0, 0, 0, 0, [rule]));

        json.Should().NotContainAny("whsec_", "sha256", "accessToken", "refreshToken", "secretReference", "CurrentSecret");
    }

    private sealed class FakeActivityReader : IIntegrationConnectionActivityReader
    {
        public IReadOnlyList<IntegrationActivityEntryDto> Rows { get; set; } = [];
        public Guid? LastAfterId { get; private set; }

        public Task<IReadOnlyList<IntegrationActivityEntryDto>> ReadAsync(
            Guid workspaceId, Guid connectionId, DateTimeOffset? afterAt, Guid? afterId, int take, CancellationToken cancellationToken)
        {
            LastAfterId = afterId;
            var rest = afterAt is null
                ? Rows
                : Rows.Where(r => r.OccurredAt < afterAt || (r.OccurredAt == afterAt && r.Id.CompareTo(afterId!.Value) < 0)).ToList();
            return Task.FromResult<IReadOnlyList<IntegrationActivityEntryDto>>(rest.Take(take).ToList());
        }
    }

    private sealed class FakeAutomationConnectionUsage : IAutomationConnectionUsage
    {
        public IReadOnlyList<AutomationRuleUsingConnection> Rules { get; set; } = [];
        public Guid? LastWorkspaceId { get; private set; }

        public Task<IReadOnlyList<AutomationRuleUsingConnection>> ListRulesUsingAsync(
            Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
        {
            LastWorkspaceId = workspaceId;
            return Task.FromResult(Rules);
        }
    }
}
