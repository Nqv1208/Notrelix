namespace Notrelix.Domain.Analytics.Schedules;

/// <summary>How often a scheduled report is cut. Every cadence fires at 06:00 UTC; weekly on Monday (the report week starts Monday 00:00 UTC), monthly on the 1st.</summary>
public enum ReportCadence
{
    Daily,
    Weekly,
    Monthly,
}

public static class ReportCadences
{
    public static readonly TimeSpan TimeOfDay = TimeSpan.FromHours(6);

    /// <summary>The first slot strictly after <paramref name="after"/>.</summary>
    public static DateTimeOffset NextAfter(ReportCadence cadence, DateTimeOffset after)
    {
        var utc = after.ToUniversalTime();
        var day = new DateTimeOffset(utc.Year, utc.Month, utc.Day, 0, 0, 0, TimeSpan.Zero);
        var candidate = cadence switch
        {
            ReportCadence.Daily => day,
            ReportCadence.Weekly => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
            ReportCadence.Monthly => day.AddDays(1 - day.Day),
            _ => throw new ArgumentOutOfRangeException(nameof(cadence)),
        } + TimeOfDay;

        while (candidate <= utc)
        {
            candidate = cadence switch
            {
                ReportCadence.Daily => candidate.AddDays(1),
                ReportCadence.Weekly => candidate.AddDays(7),
                _ => candidate.AddMonths(1),
            };
        }

        return candidate;
    }
}
