namespace Notrelix.Domain.Automation.Scheduled;

/// <summary>
/// Due-time arithmetic for a <see cref="ScheduleTriggerConfiguration"/>. Occurrences are computed from the local
/// calendar day of the schedule's own zone, so each local day yields at most one instant and a daylight-saving
/// change never fires a day twice.
/// </summary>
public static class ScheduleOccurrences
{
    /// <summary>The first occurrence strictly after <paramref name="after"/>, as a UTC instant.</summary>
    public static DateTimeOffset NextAfter(ScheduleTriggerConfiguration schedule, DateTimeOffset after)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId);
        var localDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(after, zone).DateTime);

        // A weekly schedule repeats every seven days, so 14 days always contain an occurrence.
        for (var offset = 0; offset <= 14; offset++)
        {
            var day = localDay.AddDays(offset);
            if (schedule.Repeat == ScheduleRepeat.Weekly && !schedule.Days.Contains(IsoWeekday(day)))
                continue;

            var occurrence = ToUtc(day.ToDateTime(schedule.Time), zone);
            if (occurrence > after) return occurrence;
        }

        throw new InvalidOperationException("A runnable schedule has an occurrence within 14 days.");
    }

    /// <summary>
    /// The UTC instant of a local wall time. A time that does not exist (the spring-forward gap) runs at the
    /// same wall time read in the offset in force before the gap; a time that happens twice (the fall-back
    /// overlap) runs at its first occurrence.
    /// </summary>
    public static DateTimeOffset ToUtc(DateTime localWallTime, TimeZoneInfo zone)
    {
        var local = DateTime.SpecifyKind(localWallTime, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            var offsetBeforeGap = zone.GetUtcOffset(local.AddHours(-3));
            return new DateTimeOffset(local - offsetBeforeGap, TimeSpan.Zero);
        }

        if (zone.IsAmbiguousTime(local))
        {
            var earliestOffset = zone.GetAmbiguousTimeOffsets(local).Max();
            return new DateTimeOffset(local - earliestOffset, TimeSpan.Zero);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }

    /// <summary>ISO weekday: 1 = Monday through 7 = Sunday.</summary>
    public static int IsoWeekday(DateOnly day) => day.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)day.DayOfWeek;
}
