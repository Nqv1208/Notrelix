using FluentAssertions;
using Notrelix.Domain.Automation.Scheduled;

namespace Notrelix.Domain.Tests.Automation.Scheduled;

/// <summary>UC-AUT-B05 and AUT-008: due times follow the schedule's own zone, DST gaps and overlaps included.</summary>
public class ScheduleOccurrencesTests
{
    private static ScheduleTriggerConfiguration Parse(string json) => ScheduleTriggerConfiguration.Parse(json);

    [Fact]
    public void Daily_0900Hanoi_IsTheNextLocalNineOClock()
    {
        var schedule = Parse("""{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}""");

        // 09:00 in Hanoi (UTC+7) is 02:00 UTC.
        ScheduleOccurrences.NextAfter(schedule, new DateTimeOffset(2026, 10, 11, 1, 0, 0, TimeSpan.Zero))
            .Should().Be(new DateTimeOffset(2026, 10, 11, 2, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Daily_ExactlyAtAnOccurrence_MovesToTheNextDay()
    {
        var schedule = Parse("""{"repeat":"daily","time":"09:00","timeZone":"Asia/Ho_Chi_Minh"}""");

        ScheduleOccurrences.NextAfter(schedule, new DateTimeOffset(2026, 10, 11, 2, 0, 0, TimeSpan.Zero))
            .Should().Be(new DateTimeOffset(2026, 10, 12, 2, 0, 0, TimeSpan.Zero),
                "an occurrence is strictly after the instant it was computed from, so it never fires twice");
    }

    [Fact]
    public void Weekly_RollsOverTheWeekBoundary_FromSundayToMonday()
    {
        // Mondays, Wednesdays and Fridays at 09:00 UTC.
        var schedule = Parse("""{"repeat":"weekly","time":"09:00","timeZone":"UTC","days":[1,3,5]}""");

        // 2026-10-11 is a Sunday: the next run is Monday 2026-10-12.
        ScheduleOccurrences.NextAfter(schedule, new DateTimeOffset(2026, 10, 11, 12, 0, 0, TimeSpan.Zero))
            .Should().Be(new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Weekly_SkipsTheDaysThatAreNotChosen()
    {
        var schedule = Parse("""{"repeat":"weekly","time":"09:00","timeZone":"UTC","days":[1,3,5]}""");

        // Monday 09:00 passed: Tuesday is not chosen, so Wednesday.
        ScheduleOccurrences.NextAfter(schedule, new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero))
            .Should().Be(new DateTimeOffset(2026, 10, 14, 9, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Weekly_WithSundayOnly_ReachesAcrossAFullWeek()
    {
        var schedule = Parse("""{"repeat":"weekly","time":"08:00","timeZone":"UTC","days":[7]}""");

        ScheduleOccurrences.NextAfter(schedule, new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero))
            .Should().Be(new DateTimeOffset(2026, 10, 18, 8, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Daily_KeepsTheLocalTimeAcrossDaylightSavingStart_InNewYork()
    {
        var schedule = Parse("""{"repeat":"daily","time":"09:00","timeZone":"America/New_York"}""");

        // Before the change (EST, UTC-5): 09:00 is 14:00 UTC.
        ScheduleOccurrences.NextAfter(schedule, new DateTimeOffset(2026, 3, 7, 14, 0, 0, TimeSpan.Zero))
            .Should().Be(new DateTimeOffset(2026, 3, 8, 13, 0, 0, TimeSpan.Zero), "09:00 EDT on 8 March is 13:00 UTC");
    }

    [Fact]
    public void A_NonexistentLocalTime_InTheSpringGap_RunsAtTheSameWallTimeInTheOffsetBeforeTheGap()
    {
        var newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

        // 2026-03-08 02:30 does not exist in New York: it is read at EST (UTC-5), which is 03:30 EDT.
        ScheduleOccurrences.ToUtc(new DateTime(2026, 3, 8, 2, 30, 0), newYork)
            .Should().Be(new DateTimeOffset(2026, 3, 8, 7, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public void An_AmbiguousLocalTime_InTheFallOverlap_RunsAtItsFirstOccurrence()
    {
        var newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

        // 2026-11-01 01:30 happens twice in New York; the first is at EDT (UTC-4): 05:30 UTC.
        ScheduleOccurrences.ToUtc(new DateTime(2026, 11, 1, 1, 30, 0), newYork)
            .Should().Be(new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public void FallBackDay_FiresOnceForTheDay()
    {
        var schedule = Parse("""{"repeat":"daily","time":"01:30","timeZone":"America/New_York"}""");

        var first = ScheduleOccurrences.NextAfter(schedule, new DateTimeOffset(2026, 10, 31, 12, 0, 0, TimeSpan.Zero));
        var second = ScheduleOccurrences.NextAfter(schedule, first);

        first.Should().Be(new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero));
        second.Should().BeAfter(first.AddHours(12), "the next occurrence is the following local day, not the repeated hour");
    }
}
