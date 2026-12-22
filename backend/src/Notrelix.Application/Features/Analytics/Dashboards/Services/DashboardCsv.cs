using System.Globalization;
using System.Text;
using Notrelix.Application.Features.Analytics.Dashboards.DTOs;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Application.Features.Analytics.Dashboards.Services;

/// <summary>
/// Writes an opened dashboard as CSV: one line per figure, taken from the same <see cref="DashboardDetailDto"/> the screen
/// draws, so the file never holds a line the screen hides. UTF-8 with a BOM (Excel reads Vietnamese). Text a person typed
/// (titles, names) that starts with <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, tab or CR gets a leading apostrophe so a
/// spreadsheet never runs it. A widget the viewer has no readable board for writes one <c>unavailable</c> line with no
/// value, never a 0; hidden boards are only flagged, never counted.
/// </summary>
public static class DashboardCsv
{
    public const int MaxRows = 10_000;

    private static readonly string[] Header =
        ["widget", "metric", "metric_version", "generated_at", "dimension", "label", "value", "detail"];

    public static string FileNameOf(DashboardDetailDto dashboard)
    {
        var name = new StringBuilder();
        foreach (var c in dashboard.Name.Trim())
            name.Append(char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '-');
        var stem = name.ToString().Trim();
        return (stem.Length == 0 ? "dashboard" : stem.Length > 80 ? stem[..80] : stem) + ".csv";
    }

    public static byte[] Compose(DashboardDetailDto dashboard)
    {
        var rows = new List<string?[]>();
        foreach (var widget in dashboard.Widgets)
        {
            var metric = widget.Metric;
            var figures = widget.Figures;
            var at = Iso(figures.GeneratedAt);
            void Add(string dimension, string label, string? value, string? detail = null) =>
                rows.Add([widget.Title, metric.Id, metric.Version.ToString(CultureInfo.InvariantCulture), at, dimension, label, value, detail]);

            if (figures.State != DashboardWidgetFigures.Ready)
                Add("unavailable", "no readable board", null);
            else
                AddFigures(widget, figures, Add);
            if (figures.SomeBoardsHidden)
                Add("note", "some boards are hidden from you", null);
        }

        var truncated = rows.Count > MaxRows;
        if (truncated) rows.RemoveRange(MaxRows, rows.Count - MaxRows);

        var text = new StringBuilder();
        text.Append(string.Join(',', Header)).Append("\r\n");
        foreach (var row in rows) text.Append(string.Join(',', row.Select(Cell))).Append("\r\n");
        if (truncated) text.Append("note,,,,truncated,").Append(MaxRows.ToString(CultureInfo.InvariantCulture)).Append(" rows,,\r\n");
        return [.. new UTF8Encoding(true).GetPreamble(), .. new UTF8Encoding(false).GetBytes(text.ToString())];
    }

    private static void AddFigures(DashboardWidgetDto widget, WidgetFiguresDto f, Action<string, string, string?, string?> add)
    {
        switch (Enum.Parse<WidgetType>(widget.Type))
        {
            case WidgetType.ItemsByStatus:
                foreach (var s in f.ByStatus ?? [])
                    add("status", s.Name ?? s.Category, Num(s.Count), s.Category);
                break;
            case WidgetType.CompletedVsCreated:
                foreach (var w in f.Weeks ?? [])
                {
                    add("week_created", w.WeekStart.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Num(w.Created), null);
                    add("week_completed", w.WeekStart.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Num(w.Completed), null);
                }
                break;
            case WidgetType.OpenItemsPerAssignee:
                foreach (var a in f.ByAssignee ?? [])
                {
                    var name = a.Name ?? "(unassigned)";
                    add("assignee_open", name, Num(a.Open), null);
                    add("assignee_overdue", name, Num(a.Overdue), null);
                }
                break;
            case WidgetType.OverdueItems:
                foreach (var i in f.Overdue ?? [])
                    add("overdue_item", string.IsNullOrEmpty(i.ItemKey) ? i.Name : $"{i.ItemKey} {i.Name}", Iso(i.DueAt), i.BoardTitle);
                break;
        }
    }

    private static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Cell(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (text[0] is '=' or '+' or '-' or '@' or '\t' or '\r') text = "'" + text;
        return text.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;
    }
}
