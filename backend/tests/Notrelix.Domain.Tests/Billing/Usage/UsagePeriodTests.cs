using FluentAssertions;
using Notrelix.Domain.Billing.Usage;

namespace Notrelix.Domain.Tests.Billing;

public class UsagePeriodTests
{
    [Fact]
    public void Create_ShouldSucceed()
    {
        var start = DateTimeOffset.UtcNow;
        var end = start.AddDays(30);

        var period = UsagePeriod.Create(start, end);

        period.Start.Should().Be(start);
        period.End.Should().Be(end);
    }

    [Fact]
    public void Create_WhenStartAfterEnd_ShouldThrow()
    {
        var start = DateTimeOffset.UtcNow;
        var end = start.AddDays(-1);

        var act = () => UsagePeriod.Create(start, end);
        act.Should().Throw<DomainException>().WithMessage("*start must be before end*");
    }

    [Fact]
    public void Create_WhenStartEqualsEnd_ShouldThrow()
    {
        var now = DateTimeOffset.UtcNow;
        var act = () => UsagePeriod.Create(now, now);
        act.Should().Throw<DomainException>().WithMessage("*start must be before end*");
    }

    [Fact]
    public void Equality_SameValues_ShouldBeEqual()
    {
        var now = DateTimeOffset.UtcNow;
        var p1 = UsagePeriod.Create(now, now.AddDays(30));
        var p2 = UsagePeriod.Create(now, now.AddDays(30));

        p1.Should().Be(p2);
    }

    [Fact]
    public void Equality_DifferentEnd_ShouldNotBeEqual()
    {
        var now = DateTimeOffset.UtcNow;
        var p1 = UsagePeriod.Create(now, now.AddDays(30));
        var p2 = UsagePeriod.Create(now, now.AddDays(60));

        p1.Should().NotBe(p2);
    }

    private static DateTimeOffset At(int year, int month, int day, int hour = 0) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Counting_AnOpenMonthTakesItsOwnFact() =>
        UsagePeriod.Counting(At(2026, 12, 1), At(2026, 12, 31, 23)).Start.Should().Be(At(2026, 12, 1));

    [Fact]
    public void Counting_AFactThatArrivesAfterItsMonthEndedGoesToTheOpenMonth()
    {
        var period = UsagePeriod.Counting(At(2026, 12, 31, 23), At(2027, 1, 1));

        period.Start.Should().Be(At(2027, 1, 1));
        period.End.Should().Be(At(2027, 2, 1));
    }

    [Fact]
    public void MonthOf_ReadsTheMonthInUtc() =>
        UsagePeriod.MonthOf(new DateTimeOffset(2027, 1, 1, 3, 0, 0, TimeSpan.FromHours(7))).Start.Should().Be(At(2026, 12, 1));
}
