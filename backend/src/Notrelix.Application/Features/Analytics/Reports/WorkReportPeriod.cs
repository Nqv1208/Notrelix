namespace Notrelix.Application.Features.Analytics.Reports;

/// <summary>
/// How many weeks of completions a work report covers, ending with the week of "now". The default is the
/// eight weeks the report always had; a caller may ask for a shorter or a longer period within the bounds,
/// never an unbounded one (a week costs one bucket of one aggregate, so the bound keeps the answer small).
/// </summary>
public static class WorkReportPeriod
{
    public const int DefaultWeeks = 8;
    public const int MinWeeks = 1;
    public const int MaxWeeks = 26;

    public static bool IsValid(int weeks) => weeks is >= MinWeeks and <= MaxWeeks;

    /// <summary>Monday 00:00 UTC of each of the last <paramref name="weeks"/> weeks, oldest first; the last one is the week of <paramref name="now"/>.</summary>
    public static IReadOnlyList<DateTimeOffset> WeekStarts(DateTimeOffset now, int weeks)
    {
        var day = now.UtcDateTime.Date;
        var monday = new DateTimeOffset(day.AddDays(-(((int)day.DayOfWeek + 6) % 7)), TimeSpan.Zero);
        return Enumerable.Range(0, weeks).Select(i => monday.AddDays(-7 * (weeks - 1 - i))).ToList();
    }
}
