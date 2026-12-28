using System.Globalization;
using System.Text;
using System.Text.Json;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Application.Features.WorkManagement.Common;
using Notrelix.Application.Features.WorkManagement.Common.DTOs;
using Notrelix.Application.Features.WorkManagement.Transfer;
using Notrelix.Domain.SharedKernel.Ordering;

namespace Notrelix.Application.Tests.Features.WorkManagement.Transfer;

/// <summary>
/// UC-WM-B29 and UC-WM-B31: an Item's start and due are moments, so a file shows them on the Workspace's clock and an import reads
/// them on it. A Date field is a day and stays the day that is written. A file that is exported and imported again moves nothing.
/// </summary>
public class BoardFileTimesTests : WorkManagementHandlerTestBase
{
    private const string NewYork = "America/New_York";
    private const string Hanoi = "Asia/Ho_Chi_Minh";

    private readonly BoardItem _item;
    private readonly BoardField _title;
    private readonly BoardField _due;
    private readonly BoardField _signed;
    private readonly BoardGroup _group;

    public BoardFileTimesTests()
    {
        _item = CreateBoardItem();
        BoardField Field(string name, FieldType type, string position, bool isSystem) => BoardField.Create(
            TestAccountId, TestWorkspaceId, _item.BoardId, name, type, FieldSettings.Empty(), FractionalIndex.Create(position), TestUserId, TestNow, isSystem: isSystem);
        _title = Field("Title", FieldType.Text, "a0", true);
        // Before the due, so that a column which is only called a deadline could land in the wrong one.
        _signed = Field("Signed", FieldType.Date, "a1", false);
        _due = Field("Due", FieldType.Date, "a2", true);
        _group = BoardGroup.Create(TestAccountId, TestWorkspaceId, _item.BoardId, "To do", Color.Create("#FF0000"), FractionalIndex.Create("a0"), TestUserId, TestNow);
    }

    public static TheoryData<string, string, string, string> RoundTrips()
    {
        var cases = new TheoryData<string, string, string, string>();
        foreach (var zone in new[] { NewYork, Hanoi })
            foreach (var format in new[] { TabularWriter.Csv, TabularWriter.Xlsx })
                foreach (var locale in new[] { "en", "vi" })
                    // 17:00 and 06:00 in Hanoi, midnight UTC, midnight in each zone, and a due in winter time.
                    foreach (var due in new[] { "2026-06-10T10:00:00Z", "2026-06-09T23:00:00Z", "2026-06-10T00:00:00Z", "2026-06-10T04:00:00Z", "2026-06-09T17:00:00Z", "2026-12-10T22:00:00Z" })
                        cases.Add(zone, format, locale, due);
        return cases;
    }

    [Theory]
    [MemberData(nameof(RoundTrips))]
    public async Task AFileThatIsExportedAndImportedAgain_MovesNothing(string zone, string format, string locale, string due)
    {
        var file = await ExportAsync(zone, format, locale, Instant(due));

        var planned = Import(file, zone);

        planned[_due.Id].Should().Be(Instant(due));
        planned[_signed.Id].Should().Be(new DateTimeOffset(2026, 6, 10, 0, 0, 0, TimeSpan.Zero), "a Date field stays the day that was written");
    }

    [Theory]
    [InlineData(TabularWriter.Csv)]
    [InlineData(TabularWriter.Xlsx)]
    public async Task AFileFromAnotherZone_KeepsItsInstants(string format)
    {
        var file = await ExportAsync(NewYork, format, "en", Instant("2026-06-10T21:00:00Z"));

        Import(file, Hanoi)[_due.Id].Should().Be(Instant("2026-06-10T21:00:00Z"));
    }

    [Theory]
    [InlineData(NewYork, "2026-06-10T21:00:00Z", "2026-06-10T17:00:00-04:00")]
    [InlineData(Hanoi, "2026-06-10T10:00:00Z", "2026-06-10T17:00:00+07:00")]
    [InlineData(Hanoi, "2026-06-10T00:00:00Z", "2026-06-10T07:00:00+07:00")]
    public async Task ACsv_ShowsTheWorkspacesTime_WithItsOffset(string zone, string due, string cell)
    {
        var lines = Encoding.UTF8.GetString(await ExportAsync(zone, TabularWriter.Csv, "en", Instant(due))).TrimStart('\uFEFF').Split("\r\n");

        lines[1].Split(',')[lines[0].Split(',').ToList().IndexOf("Due date")].Should().Be(cell);
    }

    [Fact]
    public async Task ASheet_NamesTheZoneInTheHeadersOfItsTimes_AndOnlyThere()
    {
        var sheet = TabularReader.Read(await ExportAsync(Hanoi, TabularWriter.Xlsx, "en", Instant("2026-06-10T10:00:00Z")));

        sheet.Headers.Where(h => h.EndsWith($" ({Hanoi})", StringComparison.Ordinal))
            .Should().Equal($"Start date ({Hanoi})", $"Due date ({Hanoi})", $"Completed at ({Hanoi})", $"Created at ({Hanoi})");
        sheet.Rows[0].Cells[sheet.Headers.ToList().IndexOf($"Due date ({Hanoi})")].Should().Be("2026-06-10T17:00:00");
    }

    [Theory]
    // A time without a zone is the Workspace's.
    [InlineData(NewYork, "10/06/2026 17:00", "2026-06-10T21:00:00Z")]
    [InlineData(Hanoi, "10/06/2026 17:00", "2026-06-10T10:00:00Z")]
    [InlineData(Hanoi, "2026-06-10 06:00", "2026-06-09T23:00:00Z")]
    [InlineData(Hanoi, "2026-06-10T00:00:00", "2026-06-09T17:00:00Z")]
    // A value with Z or an offset keeps its instant.
    [InlineData(NewYork, "2026-06-10T00:00:00Z", "2026-06-10T00:00:00Z")]
    [InlineData(NewYork, "2026-06-10T17:00:00+07:00", "2026-06-10T10:00:00Z")]
    // A day alone ends at 17:00.
    [InlineData(NewYork, "2026-06-10", "2026-06-10T21:00:00Z")]
    [InlineData(NewYork, "10/12/2026", "2026-12-10T22:00:00Z")]
    [InlineData(Hanoi, "10.6.2026", "2026-06-10T10:00:00Z")]
    // New York skips 02:30 on 8 March and shows 01:30 twice on 1 November.
    [InlineData(NewYork, "2026-03-08T02:30:00", "2026-03-08T07:30:00Z")]
    [InlineData(NewYork, "2026-11-01T01:30:00", "2026-11-01T05:30:00Z")]
    public void ADueInAFile_IsReadOnTheWorkspacesClock(string zone, string cell, string due) =>
        Plan("Due", cell, zone).Items.Single().Values.Single().Value.Data.Value.Should().Be(Stored(Instant(due)));

    [Theory]
    [InlineData("2026-06-10")]
    [InlineData("10/06/2026")]
    [InlineData("10/06/2026 23:30")]
    [InlineData("2026-06-10T23:30:00Z")]
    [InlineData("2026-06-10T01:30:00+07:00")]
    public void ADateFieldInAFile_StaysTheDayThatIsWritten(string cell)
    {
        foreach (var zone in new[] { NewYork, Hanoi })
            Plan("Signed", cell, zone).Items.Single().Values.Single().Value.Data.Value
                .Should().Be(Stored(new DateTimeOffset(2026, 6, 10, 0, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("Due", "31/06/2026")]
    [InlineData("Signed", "next week")]
    [InlineData("Due", "0026-06-10")]
    public void TextThatIsNoDate_FailsItsRow(string header, string cell) =>
        Plan(header, cell, Hanoi).Errors.Should().ContainSingle(e => e.Code == "not-date" && e.Value == cell);

    [Fact]
    public void ABracketThatIsNoZone_IsPartOfTheName()
    {
        var targets = ImportPlanner.Targets(Schema);

        ImportPlanner.Suggest(["Due (Q3)", "Signed (draft)"], targets, _due.Id).Should().BeEmpty();
        ImportPlanner.Suggest(["Deadline (UTC)", "Signed"], targets, _due.Id).Select(m => m.Target)
            .Should().Equal(_due.Id.ToString(), _signed.Id.ToString());
    }

    private ImportSchema Schema => new([_title, _signed, _due], [_group]);

    private static DateTimeOffset Instant(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    private static string Stored(DateTimeOffset moment) => JsonSerializer.Serialize(moment.ToString("O", CultureInfo.InvariantCulture));

    private ImportEvaluation Plan(string header, string cell, string zone) => ImportPlanner.Evaluate(
        new TabularData("csv", ["Title", header], [new TabularRow(1, ["Contract", cell])], 1), Schema,
        [new ColumnMap(0, ImportPlanner.Title), new ColumnMap(1, (header == "Due" ? _due : _signed).Id.ToString())], WorkspaceClock.Of(zone), collectItems: true);

    /// <summary>Reads the file and imports it by the mapping the product suggests.</summary>
    private Dictionary<Guid, DateTimeOffset> Import(byte[] file, string zone)
    {
        var data = TabularReader.Read(file);
        var mapping = ImportPlanner.Suggest(data.Headers, ImportPlanner.Targets(Schema), Schema.DueField!.Id);
        var evaluation = ImportPlanner.Evaluate(data, Schema, mapping, WorkspaceClock.Of(zone), collectItems: true);
        evaluation.Errors.Should().BeEmpty();
        return evaluation.Items.Should().ContainSingle().Which.Values
            .ToDictionary(v => v.Field.Id, v => Instant(JsonSerializer.Deserialize<string>(v.Value.Data.Value)!));
    }

    private async Task<byte[]> ExportAsync(string zone, string format, string locale, DateTimeOffset due)
    {
        SetupBoardItems(_item);
        SetupBoardFields(_title, _signed, _due);
        SetupBoardGroups(_group);
        var pages = new Mock<IBoardItemPageReader>();
        pages.Setup(p => p.ReadAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CriteriaField?>(), It.IsAny<IReadOnlyList<CriteriaField>>(),
                It.IsAny<BoardItemCriteria>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new BoardItemLanePage("", [_item.Id], 1, 1, null)]);
        var summaries = new Mock<IBoardItemSummaryBuilder>();
        summaries.Setup(b => b.BuildAsync(It.IsAny<IReadOnlyList<BoardField>>(), It.IsAny<IReadOnlyList<BoardItem>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<BoardField> _, IReadOnlyList<BoardItem> items, CancellationToken _) => items.Select(i =>
                new BoardItemSummaryDto(i.Id, i.Name, 0, [], [], 0, 0, 0, 0, "a0", DateTime.UtcNow, null, 1, ItemKey: "ERP-1",
                    FieldValues: new() { [_signed.Id.ToString()] = JsonSerializer.SerializeToElement("2026-06-10T00:00:00.000Z") })
                { DueAt = due, StartedAt = due.AddDays(-1) }).ToList());

        var table = await new BoardExportBuilder(DbContextMock.Object, pages.Object, summaries.Object, Mock.Of<IActorLookupService>(), new FixedTimeZone(zone))
            .BuildAsync(TestWorkspaceId, _item.BoardId, BoardExportBuilder.ScopeAll, null, null, locale, null, CancellationToken.None);
        using var stream = new MemoryStream();
        TabularWriter.Write(format, table.HeadersFor(format), table.Rows, stream);
        return stream.ToArray();
    }
}
