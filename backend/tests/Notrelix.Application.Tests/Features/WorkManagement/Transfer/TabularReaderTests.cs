using System.IO.Compression;
using System.Text;
using Notrelix.Application.Features.WorkManagement.Transfer;

namespace Notrelix.Application.Tests.Features.WorkManagement.Transfer;

/// <summary>UC-WM-B29: an XLSX is read whole. Excel writes a sheet without a space between two cells and keeps the text in one shared list.</summary>
public class TabularReaderTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    [Fact]
    public void AWorkbookAsExcelSavesIt_LosesNoCell()
    {
        var data = TabularReader.Read(Workbook(
            strings: "<si><t>Title</t></si><si><t>Budget</t></si><si><t>Effort</t></si><si><t>Due</t></si><si><t>Paid</t></si><si><r><t>Kho </t></r><r><t>hàng</t></r></si>",
            sheet: """
                <row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1" t="s"><v>1</v></c><c r="C1" t="s"><v>2</v></c><c r="D1" t="s"><v>3</v></c><c r="E1" t="s"><v>4</v></c></row>
                <row r="2"><c r="A2" t="s"><v>5</v></c><c r="B2"><v>12.5</v></c><c r="C2"><v>3</v></c><c r="D2" s="1"><v>46183</v></c><c r="E2" t="b"><v>1</v></c></row>
                """.Replace("\n", "")));

        data.Headers.Should().Equal("Title", "Budget", "Effort", "Due", "Paid");
        data.Rows.Should().ContainSingle().Which.Cells.Should().Equal("Kho hàng", "12.5", "3", "2026-06-10", "true");
    }

    [Theory]
    [InlineData("1", "46183", "2026-06-10")]
    [InlineData("1", "46183.75", "2026-06-10T18:00:00")]
    [InlineData("2", "46183", "2026-06-10T00:00:00")]
    [InlineData("3", "46183", "2026-06-10T00:00:00")]
    public void AMidnight_IsATimeOnlyWhereTheCellShowsTheTime(string style, string serial, string read) =>
        TabularReader.Read(Workbook("<si><t>Due</t></si>", $"<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c></row><row r=\"2\"><c r=\"A2\" s=\"{style}\"><v>{serial}</v></c></row>"))
            .Rows.Single().Cells.Should().Equal(read);

    private static byte[] Workbook(string strings, string sheet)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string xml) { using var s = zip.CreateEntry(name).Open(); s.Write(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + xml)); }
            Add("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/></Types>");
            Add("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relations}\"><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Add("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"{Relations}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Add("xl/styles.xml", $"<styleSheet xmlns=\"{Main}\"><numFmts count=\"1\"><numFmt numFmtId=\"170\" formatCode=\"dd/mm/yyyy\\ hh:mm\"/></numFmts><cellXfs count=\"4\"><xf numFmtId=\"0\"/><xf numFmtId=\"14\"/><xf numFmtId=\"22\"/><xf numFmtId=\"170\"/></cellXfs></styleSheet>");
            Add("xl/sharedStrings.xml", $"<sst xmlns=\"{Main}\">{strings}</sst>");
            Add("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{Main}\"><sheetData>{sheet}</sheetData></worksheet>");
        }

        return stream.ToArray();
    }
}
