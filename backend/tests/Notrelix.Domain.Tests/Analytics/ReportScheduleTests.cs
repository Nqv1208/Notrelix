using FluentAssertions;
using Notrelix.Domain.Analytics.Schedules;
using Notrelix.Domain.Common.Exceptions;

namespace Notrelix.Domain.Tests.Analytics;

public class ReportScheduleTests
{
    // 2026-12-14 is a Monday.
    private static DateTimeOffset At(int month, int day, int hour = 0) => new(2026, month, day, hour, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(ReportCadence.Daily, 12, 14, 5, 12, 14, 6)]
    [InlineData(ReportCadence.Daily, 12, 14, 6, 12, 15, 6)]
    [InlineData(ReportCadence.Weekly, 12, 14, 5, 12, 14, 6)]
    [InlineData(ReportCadence.Weekly, 12, 14, 7, 12, 21, 6)]
    [InlineData(ReportCadence.Weekly, 12, 17, 12, 12, 21, 6)]
    [InlineData(ReportCadence.Monthly, 12, 1, 5, 12, 1, 6)]
    [InlineData(ReportCadence.Monthly, 12, 14, 9, 1, 1, 6)]
    public void The_next_slot_is_the_first_one_after_the_instant(ReportCadence cadence, int m, int d, int h, int em, int ed, int eh)
    {
        var expectedYear = em < m ? 2027 : 2026;
        var next = ReportCadences.NextAfter(cadence, At(m, d, h));

        next.Should().Be(new DateTimeOffset(expectedYear, em, ed, eh, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void A_slot_is_taken_once_and_a_long_stop_replays_no_missed_slot()
    {
        var schedule = ReportSchedule.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ReportCadence.Weekly,
            [Guid.NewGuid()], At(11, 1));

        var due = schedule.NextRunAt;
        schedule.TakeSlot(At(12, 14, 8));

        due.Should().BeBefore(At(12, 14, 8));
        schedule.LastRunAt.Should().Be(At(12, 14, 8));
        schedule.NextRunAt.Should().Be(At(12, 21, 6), "the missed weeks are not replayed");
    }

    [Fact]
    public void Recipients_are_made_distinct_and_bounded()
    {
        var one = Guid.NewGuid();
        var schedule = ReportSchedule.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), one, ReportCadence.Daily, [one, one], At(12, 14));
        schedule.RecipientUserIds.Should().Equal(one);

        var none = () => ReportSchedule.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), one, ReportCadence.Daily, [], At(12, 14));
        var tooMany = () => ReportSchedule.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), one, ReportCadence.Daily,
            Enumerable.Range(0, ReportSchedule.MaxRecipients + 1).Select(_ => Guid.NewGuid()), At(12, 14));
        none.Should().Throw<BusinessRuleException>();
        tooMany.Should().Throw<BusinessRuleException>();
    }
}
