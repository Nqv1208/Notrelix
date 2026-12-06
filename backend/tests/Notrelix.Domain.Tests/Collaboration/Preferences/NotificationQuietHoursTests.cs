using FluentAssertions;
using Notrelix.Domain.Collaboration;
using Notrelix.Domain.Collaboration.Preferences;

namespace Notrelix.Domain.Tests.Collaboration.Preferences;

/// <summary>When a person's daily quiet hours hold their email, read in their own time zone.</summary>
public sealed class NotificationQuietHoursTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
    private static readonly NotificationQuietHours Weeknights = new(true, new TimeOnly(21, 0), new TimeOnly(7, 0), NotificationQuietHours.Weekdays);

    private static DateTimeOffset At(int day, int hour, int minute = 0) => new(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(7));

    [Theory]
    [InlineData(30, 21, 0, true)]   // Monday 21:00 starts the window
    [InlineData(30, 20, 59, false)]
    [InlineData(30, 23, 30, true)]
    [InlineData(30, 6, 59, false)]  // Monday 06:59 belongs to Sunday night, not a weekday window
    [InlineData(28, 2, 0, true)]    // Saturday 02:00 belongs to Friday night
    [InlineData(28, 22, 0, false)]  // Saturday night is not a weekday window
    [InlineData(27, 7, 0, false)]   // the end is not quiet
    public void AWindowOverMidnight_BelongsToTheDayItStarts_UCCOLG13(int day, int hour, int minute, bool quiet)
    {
        Weeknights.IsQuietAt(At(day, hour, minute).ToUniversalTime(), Zone).Should().Be(quiet);
    }

    [Fact]
    public void EveryDay_Off_AndADaytimeWindow_UCCOLG13()
    {
        (Weeknights with { Days = NotificationQuietHours.EveryDay }).IsQuietAt(At(28, 22), Zone).Should().BeTrue();
        (Weeknights with { Enabled = false }).IsQuietAt(At(30, 23), Zone).Should().BeFalse();
        var lunch = new NotificationQuietHours(true, new TimeOnly(12, 0), new TimeOnly(13, 0), NotificationQuietHours.EveryDay);
        lunch.IsQuietAt(At(30, 12, 30), Zone).Should().BeTrue();
        lunch.IsQuietAt(At(30, 13, 0), Zone).Should().BeFalse();
    }

    [Fact]
    public void TheSameInstant_IsReadInThePersonsZone_UCCOLG13()
    {
        var utc = new DateTimeOffset(2026, 11, 30, 15, 0, 0, TimeSpan.Zero); // 22:00 in Hanoi, 15:00 in UTC
        Weeknights.IsQuietAt(utc, Zone).Should().BeTrue();
        Weeknights.IsQuietAt(utc, TimeZoneInfo.Utc).Should().BeFalse();
    }

    [Fact]
    public void QuietHoursAloneCreateASet_AndAnInvalidWindowIsRefused_UCCOLG13()
    {
        var now = At(30, 9);
        var set = NotificationPreferenceSet.Create(Guid.NewGuid(), [], now, Weeknights);
        set.Should().NotBeNull();
        set!.QuietHours.Should().Be(Weeknights);

        set.Apply([], now, Weeknights).Should().BeFalse("the same quiet hours are a no-op");
        set.Apply([], now, Weeknights with { To = new TimeOnly(8, 0) }).Should().BeTrue();
        set.Version.Should().Be(2);

        NotificationPreferenceSet.Create(Guid.NewGuid(), [], now, NotificationQuietHours.Default).Should().BeNull("the default changes nothing");
        var same = () => set.Apply([], now, Weeknights with { To = Weeknights.From });
        same.Should().Throw<BusinessRuleException>().Which.RuleCode.Should().Be(CollaborationRuleCodes.Collaboration_NotificationPreference_InvalidQuietHours);
        var odd = () => set.Apply([], now, Weeknights with { From = new TimeOnly(21, 10) });
        odd.Should().Throw<BusinessRuleException>();
        var days = () => set.Apply([], now, Weeknights with { Days = "weekends" });
        days.Should().Throw<BusinessRuleException>();
    }

    [Fact]
    public void APause_IsSetClearedAndRefusedWhenPastOrBeyondNinetyDays_UCCOLG13()
    {
        var now = At(30, 9);
        var set = NotificationPreferenceSet.Create(Guid.NewGuid(), [], now, pause: new NotificationPause(now.AddHours(2)));
        set.Should().NotBeNull();
        set!.PausedUntil.Should().Be(now.AddHours(2));

        set.Apply([], now, pause: new NotificationPause(now.AddHours(2))).Should().BeFalse("the same pause is a no-op");
        set.Apply([], now, pause: new NotificationPause(null)).Should().BeTrue();
        set.PausedUntil.Should().BeNull();
        set.Version.Should().Be(2);

        NotificationPreferenceSet.Create(Guid.NewGuid(), [], now, pause: new NotificationPause(null)).Should().BeNull("no pause is the default");
        foreach (var bad in new[] { now, now.AddMinutes(-1), now.AddDays(NotificationPause.MaxDays).AddSeconds(1) })
        {
            var act = () => set.Apply([], now, pause: new NotificationPause(bad));
            act.Should().Throw<BusinessRuleException>().Which.RuleCode.Should().Be(CollaborationRuleCodes.Collaboration_NotificationPreference_InvalidPause);
        }
    }
}
