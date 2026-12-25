using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Notrelix.Application.Common.Storage;
using Notrelix.Application.Features.WorkManagement.Transfer;

namespace Notrelix.Application.Tests.Features.WorkManagement.Transfer;

/// <summary>
/// UC-WM-B29: an XLSX is read whole. A spreadsheet program writes a sheet without a space between two cells and keeps
/// the text in one shared list. The limits and the refusals of an unsafe workbook are tested here too.
/// </summary>
public class TabularReaderTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelations = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Sheet = "xl/worksheets/sheet1.xml";

    /// <summary>LibreOffice 26.8 opened a small sheet and saved it as this XLSX; no part of the XLSX was written by hand.</summary>
    [Fact]
    public void AWorkbookThatLibreOfficeSaved_LosesNoCell()
    {
        var data = TabularReader.Read(File.ReadAllBytes(Path.Combine(
            AppContext.BaseDirectory, "Features", "WorkManagement", "Transfer", "Files", "saved-by-libreoffice.xlsx")));

        data.Headers.Should().Equal("Tên việc", "Ngân sách", "Số ngày", "Tổng", "Ghi chú", "Ngày ký", "Bắt đầu", "Đã trả");
        data.TotalRows.Should().Be(3);
        // Text with a bold word, a formula with its stored number, two lines in one cell, a day, a time and a yes.
        data.Rows[0].Cells.Should().Equal("Kho hàng & bến", "12.5", "3", "37.5", "dòng một\ndòng hai", "2026-06-10", "2026-06-10T17:00:00", "true");
        // Empty cells between filled ones, and a formula whose stored result is a day.
        data.Rows[1].Cells.Should().Equal("Hợp đồng", null, "8", null, null, "2026-07-10", null, "false");
        // A formula whose stored result is text, and a row that ends early.
        data.Rows[2].Cells.Should().Equal("Hợp đồng 2", "-4", "0", null, null, null, null, null);
    }

    /// <summary>The markup of Excel: row spans, empty cells that only carry a style, a shared formula, a reading aid, an error.</summary>
    [Fact]
    public void AWorkbookInTheMarkupOfExcel_LosesNoCell()
    {
        var data = TabularReader.Read(Workbook(
            strings: "<si><t>Title</t></si><si><t>Budget</t></si><si><t>Effort</t></si><si><t>Due</t></si><si><t>Paid</t></si>"
                + "<si><r><t xml:space=\"preserve\">Kho </t></r><r><rPr><b/></rPr><t>hàng</t></r></si><si><t>東京</t><rPh sb=\"0\" eb=\"2\"><t>トウキョウ</t></rPh><phoneticPr fontId=\"1\"/></si><si><t/></si>",
            sheet: "<row r=\"1\" spans=\"1:5\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>2</v></c><c r=\"D1\" t=\"s\"><v>3</v></c><c r=\"E1\" t=\"s\"><v>4</v></c></row>"
                + "<row r=\"2\" spans=\"1:5\"><c r=\"A2\" t=\"s\"><v>5</v></c><c r=\"B2\"><v>12.5</v></c><c r=\"C2\"><f t=\"shared\" ref=\"C2:C3\" si=\"0\">B2*2</f><v>25</v></c><c r=\"D2\" s=\"1\"><v>46183</v></c><c r=\"E2\" t=\"b\"><v>1</v></c></row>"
                + "<row r=\"3\" spans=\"1:5\"><c r=\"A3\" t=\"s\"><v>6</v></c><c r=\"B3\" s=\"1\"/><c r=\"C3\"><f t=\"shared\" si=\"0\"/><v>0</v></c><c r=\"D3\" t=\"e\"><v>#N/A</v></c><c r=\"E3\" t=\"b\"><v>0</v></c></row>"
                + "<row r=\"4\" spans=\"1:5\"><c r=\"A4\" t=\"inlineStr\"><is><r><t>In </t></r><r><t>line</t></r></is></c><c r=\"B4\"><v>7</v></c><c r=\"C4\" t=\"s\"><v>7</v></c><c r=\"E4\" t=\"str\"><f>\"a\"&amp;\"b\"</f><v>ab</v></c></row>"));

        data.Headers.Should().Equal("Title", "Budget", "Effort", "Due", "Paid");
        data.Rows.Should().HaveCount(3);
        data.Rows[0].Cells.Should().Equal("Kho hàng", "12.5", "25", "2026-06-10", "true");
        data.Rows[1].Cells.Should().Equal("東京", null, "0", null, "false");
        data.Rows[2].Cells.Should().Equal("In line", "7", null, null, "ab");
    }

    /// <summary>Excel stores the binary form of a number; the import takes the number the person saw in the sheet.</summary>
    [Theory]
    [InlineData("12.5", "12.5")]
    [InlineData("-4", "-4")]
    [InlineData("1.1000000000000001", "1.1")]
    [InlineData("0.30000000000000004", "0.3")]
    [InlineData("5.5511151231257827E-17", "0.0000000000000000555111512313")]
    [InlineData("1.0000000000000001E-5", "0.00001")]
    [InlineData("1E+20", "100000000000000000000")]
    [InlineData("9007199254740991", "9007199254740991")]
    [InlineData("1234567890123456.78", "1234567890123456.78")]
    public void ANumberIsReadAsTheSheetShowsIt(string stored, string read)
    {
        var data = TabularReader.Read(Workbook("", $"<row r=\"1\"><c r=\"A1\" t=\"str\"><v>Budget</v></c></row><row r=\"2\"><c r=\"A2\"><v>{stored}</v></c></row>"));

        data.Rows[0].Cells.Should().Equal(read);
        ImportPlanner.TryNumber(read, out _).Should().BeTrue();
    }

    [Theory]
    [InlineData("1", "46183", "2026-06-10")]
    [InlineData("1", "46183.75", "2026-06-10T18:00:00")]
    [InlineData("2", "46183", "2026-06-10T00:00:00")]
    [InlineData("3", "46183", "2026-06-10T00:00:00")]
    public void AMidnight_IsATimeOnlyWhereTheCellShowsTheTime(string style, string serial, string read) =>
        TabularReader.Read(DueCell(style, serial)).Rows.Single().Cells.Should().Equal(read);

    /// <summary>A workbook of Excel for Mac may count its days from 1904; the same day then has a number that is 1,462 smaller.</summary>
    [Theory]
    [InlineData("date1904=\"1\"", "2026-06-10T18:00:00")]
    [InlineData("date1904=\"true\"", "2026-06-10T18:00:00")]
    [InlineData("date1904=\"0\"", "2022-06-09T18:00:00")]
    [InlineData("", "2022-06-09T18:00:00")]
    public void AWorkbookThatCountsFrom1904_KeepsItsDays(string setting, string read)
    {
        var workbook = $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relations}\"><workbookPr {setting}/><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>";

        TabularReader.Read(DueCell("2", "44721.75", ("xl/workbook.xml", workbook))).Rows.Single().Cells.Should().Equal(read);
    }

    [Fact]
    public void AFilledColumnWithoutAHeadingIsOfferedAndNotDropped()
    {
        var csv = TabularReader.Read("Title,,Effort\nKho,a,1,extra,\nBến,b,2,,\n"u8.ToArray());

        csv.Headers.Should().Equal("Title", "#2", "Effort", "#4");
        csv.Rows[0].Cells.Should().Equal("Kho", "a", "1", "extra");
        csv.Rows[1].Cells.Should().Equal("Bến", "b", "2", null);
    }

    [Fact]
    public void RowsPastTheLimitAreCountedAndNotKept()
    {
        TabularReader.Read(Workbook("", Rows(TabularReader.MaxRows))).Should().Match<TabularData>(d => d.TotalRows == 5_000 && d.Rows.Count == 5_000);
        TabularReader.Read(Workbook("", Rows(TabularReader.MaxRows + 1))).Should().Match<TabularData>(d => d.TotalRows == 5_001 && d.Rows.Count == 5_000);
    }

    [Fact]
    public async Task AFileOver5000RowsOrOver10MegabytesIsRefusedAndNotStored()
    {
        var storage = new Mock<IStorageService>(MockBehavior.Strict);
        var jobs = new Mock<IBoardTransferJobs>(MockBehavior.Strict);
        var handler = new StartBoardImportCommandHandler(null!, jobs.Object, storage.Object, null!, null!, null!, null!);

        var rows = await handler.Handle(new StartBoardImportCommand(Guid.NewGuid(), "rows.xlsx", new MemoryStream(Workbook("", Rows(TabularReader.MaxRows + 1)))), default);
        var size = await handler.Handle(new StartBoardImportCommand(Guid.NewGuid(), "size.xlsx", new MemoryStream(new byte[TabularReader.MaxFileBytes + 1])), default);

        rows.Should().Match<ImportUploadDto>(r => r.JobId == null && r.Rejection == "too-many-rows" && r.RowCount == 5_001);
        size.Should().Match<ImportUploadDto>(r => r.JobId == null && r.Rejection == "too-large");
    }

    [Fact]
    public void ASheetWithMoreThan100ColumnsIsRefused()
    {
        string Header(int columns) => "<row r=\"1\">" + string.Concat(Enumerable.Range(0, columns).Select(i => $"<c r=\"{Column(i)}1\"><v>{i}</v></c>")) + "</row><row r=\"2\"><c r=\"A2\"><v>1</v></c></row>";

        TabularReader.Read(Workbook("", Header(100))).Headers.Should().HaveCount(100);
        Refusal(Workbook("", Header(101))).Should().Be(TabularReader.TooManyColumns);
    }

    /// <summary>A small file may unpack to a huge one: the size it declares is checked first, then the size it really has.</summary>
    [Theory]
    [InlineData(Sheet, int.MaxValue)]
    [InlineData("xl/sharedStrings.xml", int.MaxValue)]
    [InlineData(Sheet, 200)]
    [InlineData("xl/sharedStrings.xml", 200)]
    public void AWorkbookThatUnpacksToMoreThanItMayIsRefused(string part, int declared)
    {
        var strings = string.Concat(Enumerable.Repeat("<si><t>text</t></si>", 1_000));

        Refusal(DeclareSize(Workbook(strings, Rows(100)), part, declared)).Should().Be(TabularReader.Unsafe);
    }

    [Fact]
    public void AWorkbookOfMoreThan1000PartsIsRefused() =>
        Refusal(Workbook("", Rows(1), Enumerable.Range(0, 1_000).Select(i => ($"xl/media/{i}.xml", "<a/>")).ToArray())).Should().Be(TabularReader.Unsafe);

    /// <summary>No entity is resolved, from outside or inside: a document type is not read at all.</summary>
    [Theory]
    [InlineData("xl/workbook.xml", "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/hostname\">]>")]
    [InlineData("xl/sharedStrings.xml", "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/hostname\">]>")]
    [InlineData("xl/styles.xml", "<!DOCTYPE x SYSTEM \"http://127.0.0.1/x.dtd\">")]
    [InlineData(Sheet, "<!DOCTYPE x [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY e \"&a;&a;&a;&a;&a;&a;&a;&a;\">]>")]
    public void AWorkbookThatNamesEntitiesIsRefused(string part, string documentType) =>
        Refusal(Workbook("<si><t>&e;</t></si>", "<row r=\"1\"><c r=\"A1\" t=\"str\"><v>&e;</v></c></row>", (part, documentType)))
            .Should().BeOneOf(TabularReader.Unsafe, TabularReader.Malformed);

    [Theory]
    [InlineData("xl/vbaProject.bin", "x")]
    [InlineData("xl/externalLinks/externalLink1.xml", "<a/>")]
    [InlineData("xl/embeddings/oleObject1.bin", "x")]
    [InlineData("xl/worksheets/_rels/sheet1.xml.rels", $"<Relationships xmlns=\"{PackageRelations}\"><Relationship Id=\"rId1\" Type=\"{Relations}/oleObject\" Target=\"file:///c:/x\" TargetMode=\"External\"/></Relationships>")]
    public void AWorkbookWithMacrosObjectsOrLinksToOtherFilesIsRefused(string part, string content) =>
        Refusal(Workbook("", Rows(1), (part, content))).Should().Be(TabularReader.Unsafe);

    private static byte[] DueCell(string style, string serial, params (string Name, string Xml)[] extra) =>
        Workbook("<si><t>Due</t></si>", $"<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c></row><row r=\"2\"><c r=\"A2\" s=\"{style}\"><v>{serial}</v></c></row>", extra);

    private static string Refusal(byte[] file) =>
        FluentActions.Invoking(() => TabularReader.Read(file)).Should().Throw<TabularFileException>().Which.Code;

    private static string Rows(int count) =>
        "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Title</t></is></c></row>"
        + string.Concat(Enumerable.Range(2, count).Select(r => $"<row r=\"{r}\"><c r=\"A{r}\"><v>{r}</v></c></row>"));

    private static string Column(int index) => index < 26 ? $"{(char)('A' + index)}" : $"{(char)('A' + (index / 26) - 1)}{(char)('A' + (index % 26))}";

    /// <summary>A workbook of one sheet. A document type goes before the text of the part it names; any other extra part is added or takes its place.</summary>
    private static byte[] Workbook(string strings, string sheet, params (string Name, string Xml)[] extra)
    {
        var parts = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/></Types>",
            ["xl/workbook.xml"] = $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relations}\"><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>",
            ["xl/_rels/workbook.xml.rels"] = $"<Relationships xmlns=\"{PackageRelations}\"><Relationship Id=\"rId1\" Type=\"{Relations}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>",
            ["xl/styles.xml"] = $"<styleSheet xmlns=\"{Main}\"><numFmts count=\"1\"><numFmt numFmtId=\"170\" formatCode=\"dd/mm/yyyy\\ hh:mm\"/></numFmts><cellXfs count=\"4\"><xf numFmtId=\"0\"/><xf numFmtId=\"14\"/><xf numFmtId=\"22\"/><xf numFmtId=\"170\"/></cellXfs></styleSheet>",
            ["xl/sharedStrings.xml"] = $"<sst xmlns=\"{Main}\">{strings}</sst>",
            [Sheet] = $"<worksheet xmlns=\"{Main}\"><sheetData>{sheet}</sheetData></worksheet>",
        };
        foreach (var (name, xml) in extra) parts[name] = xml.StartsWith("<!DOCTYPE", StringComparison.Ordinal) ? xml + parts[name] : xml;

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, xml) in parts)
            {
                using var part = zip.CreateEntry(name).Open();
                part.Write(Encoding.UTF8.GetBytes(xml));
            }
        }

        return stream.ToArray();
    }

    /// <summary>Writes another unpacked size for one part into the list of contents at the end of the zip.</summary>
    private static byte[] DeclareSize(byte[] zip, string part, int size)
    {
        var name = Encoding.UTF8.GetBytes(part);
        for (var i = zip.AsSpan().LastIndexOf(name); i >= 46; i = zip.AsSpan(0, i).LastIndexOf(name))
        {
            if (!zip.AsSpan(i - 46, 4).SequenceEqual("PK\u0001\u0002"u8)) continue;
            BinaryPrimitives.WriteInt32LittleEndian(zip.AsSpan(i - 46 + 24), size);
            return zip;
        }

        throw new InvalidOperationException($"No part {part}.");
    }
}
