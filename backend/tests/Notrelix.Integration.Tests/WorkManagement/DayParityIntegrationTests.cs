using System.Text.Json;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Application.Features.WorkManagement.Boards.Queries.GetFullBoard;
using Notrelix.Application.Features.WorkManagement.Ports.Collaboration;
using Notrelix.Application.Features.Workspaces.Settings.Services;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.SharedKernel.Ordering;
using Notrelix.Domain.WorkManagement.BoardGroups;
using Notrelix.Domain.WorkManagement.Boards;
using Notrelix.Domain.WorkManagement.Fields;
using Notrelix.Domain.WorkManagement.Items;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data.WorkManagement;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.WorkManagement;

/// <summary>
/// UC-WM-C11 and UC-WM-H14: the paged read of a large board keeps the items that the web client keeps on a small one,
/// for a Date field (a day, the same in every time zone) and for the due (a moment, on the day of the Workspace's time
/// zone). Both sides read <c>backend/contracts/fixtures/day-parity.v1.json</c> (<c>day-parity.unit.test.ts</c>).
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class DayParityIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 3, 40, 0, TimeSpan.Zero);

    private readonly PostgresTestContainer _db;
    private readonly JsonElement _fixture;
    private readonly Dictionary<string, Guid> _fieldIds = [];
    private readonly Guid _accountId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private Guid _workspaceId;
    private Guid _boardId;

    public DayParityIntegrationTests(PostgresTestContainer db)
    {
        _db = db;
        _fixture = JsonDocument.Parse(File.ReadAllText(FixturePath())).RootElement;
    }

    public Task InitializeAsync() => new DatabaseReset(_db.OwnerConnectionString).ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData("America/New_York")]
    [InlineData("Pacific/Kiritimati")]
    public async Task EveryCaseOfTheFixture_KeepsTheClientsItems(string timeZone)
    {
        await SeedAsync(timeZone);
        var cases = _fixture.GetProperty("zones").EnumerateArray()
            .Single(zone => zone.GetProperty("timeZone").GetString() == timeZone)
            .GetProperty("cases").EnumerateArray().ToList();
        cases.Should().NotBeEmpty();

        var failures = new List<string>();
        foreach (var c in cases)
        {
            var actual = await ReadAsync(FilterOf(c.GetProperty("condition")));
            var expected = c.GetProperty("expected").EnumerateArray().Select(e => e.GetString()!).ToList();
            if (!actual.SequenceEqual(expected)) failures.Add($"{c.GetProperty("name").GetString()}: [{string.Join(", ", actual)}] vs [{string.Join(", ", expected)}]");
        }

        failures.Should().BeEmpty();
    }

    [Fact]
    public async Task AWorkspaceThatNeverChoseAZone_ReadsTheDueInTheProductsDefault()
    {
        await SeedAsync(timeZone: null);

        // 18:30 UTC on 10 June and 01:00 UTC on 11 June are both on 11 June in Hà Nội; 09:00 UTC is still the 10th.
        (await ReadAsync(FilterOf("due", "equals", "2026-06-11"))).Should().Equal("due-afternoon", "due-evening");
        (await ReadAsync(FilterOf("due", "equals", "2026-06-10"))).Should().Equal("due-morning");
    }

    private async Task SeedAsync(string? timeZone)
    {
        var workspace = Workspace.Create(_accountId, _userId, "Days WS", $"days-{Guid.NewGuid():N}", Now);
        if (timeZone is not null) workspace.UpdateSettings(WorkspaceSettings.Create(timeZone: timeZone), _userId, Now);
        _workspaceId = workspace.Id;
        var board = Board.Create(_accountId, workspace.Id, _userId, "Days", null, Now, itemKeyPrefix: "DAY");
        _boardId = board.Id;
        var group = BoardGroup.Create(_accountId, workspace.Id, board.Id, "Group", Color.Create("#808080"), FractionalIndex.Create("a0"), _userId, Now);

        // The Status field lays the paged read out in lanes; the items sit in the lane without a status.
        var status = BoardField.Create(_accountId, workspace.Id, board.Id, "Status", FieldType.Status,
            FieldSettings.Create(JsonValue.Create("{\"transitions\":{}}")), FractionalIndex.Create("a0"), _userId, Now);
        status.AddDefaultStatusOptions(_userId, Now);
        var fields = new Dictionary<string, BoardField>();
        var position = 1;
        foreach (var f in _fixture.GetProperty("fields").EnumerateArray())
        {
            var key = f.GetProperty("key").GetString()!;
            fields[key] = BoardField.Create(_accountId, workspace.Id, board.Id, f.GetProperty("name").GetString()!, FieldType.Date, FieldSettings.Empty(),
                FractionalIndex.Create($"a{position++}"), _userId, Now, isSystem: f.TryGetProperty("system", out var system) && system.GetBoolean());
            _fieldIds[key] = fields[key].Id;
        }

        var items = new List<BoardItem>();
        foreach (var entry in _fixture.GetProperty("items").EnumerateArray())
        {
            var (sequence, itemKey) = board.GenerateNextItemIdentity(_userId, Now);
            var item = BoardItem.CreateRoot(_accountId, workspace.Id, board.Id, group.Id, entry.GetProperty("key").GetString()!,
                FractionalIndex.Create($"b{items.Count:D2}"), _userId, Now, itemKey, sequence);
            if (entry.TryGetProperty("due", out var due)) item.SetTimeline(null, due.GetDateTimeOffset(), _userId, Now);
            foreach (var value in entry.GetProperty("values").EnumerateObject())
            {
                item.UpdateFieldValue(fields[value.Name], FieldValue.Create(JsonValue.Create(value.Value.GetRawText())), _userId, Now);
            }

            items.Add(item);
        }

        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Workspaces.Add(workspace);
        seed.Boards.Add(board);
        seed.BoardGroups.Add(group);
        seed.BoardFields.Add(status);
        seed.BoardFields.AddRange(fields.Values);
        seed.BoardItems.AddRange(items);
        await seed.SaveChangesAsync();
    }

    /// <summary>The names of the items one paged read keeps, through the handler that a board request reaches.</summary>
    private async Task<List<string>> ReadAsync(string filter)
    {
        await using var context = _db.CreateOwnerContext(Request().Tenant);
        var summaries = new BoardItemSummaryBuilder(context, Actors(), Collaboration(), Request());
        var pages = new PostgresBoardItemPageReader(context, new WorkspaceTimeZoneFacts(context));
        var result = await new GetFullBoardQueryHandler(context, Actors(), summaries, pages, Mock.Of<IResourceVisibility>(), Request())
            .Handle(new GetFullBoardQuery(_boardId, 50, Filter: filter), CancellationToken.None);
        result.Succeeded.Should().BeTrue();
        return result.Data!.Lists.SelectMany(l => l.BoardItems).Select(i => i.Name).ToList();
    }

    private string FilterOf(JsonElement condition) => FilterOf(condition.EnumerateArray().Select(p => p.GetString()!).ToArray());

    private string FilterOf(params string[] condition) =>
        "c2:and~" + string.Join(".", condition.Skip(1).Prepend(_fieldIds[condition[0]].ToString()).Select(Uri.EscapeDataString));

    private static string FixturePath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "contracts", "fixtures", "day-parity.v1.json");
            if (File.Exists(candidate)) return candidate;
        }

        throw new FileNotFoundException("backend/contracts/fixtures/day-parity.v1.json was not found above the test binaries.");
    }

    private static IActorLookupService Actors()
    {
        var actors = new Mock<IActorLookupService>();
        actors.Setup(a => a.FindManyAsync(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ActorSnapshot>());
        return actors.Object;
    }

    private static IWorkManagementCollaborationReadPort Collaboration()
    {
        var port = new Mock<IWorkManagementCollaborationReadPort>();
        port.Setup(p => p.GetCountsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) =>
                (IReadOnlyDictionary<Guid, WorkItemCollaborationCounts>)ids.ToDictionary(id => id, _ => new WorkItemCollaborationCounts(0, 0)));
        return port.Object;
    }

    private FakeCurrentRequestContext Request()
    {
        var request = new FakeCurrentRequestContext().AsUser(_userId);
        request.Tenant.SetWorkspace(_accountId, _workspaceId, _userId);
        return request;
    }

    private static ICurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }
}
