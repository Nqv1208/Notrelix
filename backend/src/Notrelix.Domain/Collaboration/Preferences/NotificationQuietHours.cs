namespace Notrelix.Domain.Collaboration.Preferences;

/// <summary>
/// A person's daily quiet hours (UC-COL-G13): while on, from <see cref="From"/> to <see cref="To"/> in the person's own time zone, on the
/// <see cref="Days"/> the window starts, no email is sent (it is held until the window ends); in-app notifications still arrive. A window whose
/// end is before its start runs over midnight and belongs to the day it starts (Friday 21:00 to Saturday 07:00 is a weekday window).
/// </summary>
public sealed record NotificationQuietHours(bool Enabled, TimeOnly From, TimeOnly To, string Days)
{
    public const string Weekdays = "weekdays";
    public const string EveryDay = "every-day";

    public static readonly IReadOnlyList<string> AllDays = [Weekdays, EveryDay];

    /// <summary>Off, 21:00 to 07:00 on weekdays: what a person sees before choosing (artboard Final-Account).</summary>
    /// <remarks>A new instance on every read: EF Core owns one instance per preference set and refuses a shared one.</remarks>
    public static NotificationQuietHours Default => new(false, new TimeOnly(21, 0), new TimeOnly(7, 0), Weekdays);

    /// <summary>Whether <paramref name="utc"/> falls inside the window in <paramref name="zone"/>.</summary>
    public bool IsQuietAt(DateTimeOffset utc, TimeZoneInfo zone)
    {
        if (!Enabled || From == To)
            return false;

        var local = TimeZoneInfo.ConvertTime(utc, zone);
        var time = TimeOnly.FromDateTime(local.DateTime);
        if (From < To)
            return time >= From && time < To && Applies(local.DayOfWeek);
        if (time >= From)
            return Applies(local.DayOfWeek);
        return time < To && Applies(local.AddDays(-1).DayOfWeek);
    }

    private bool Applies(DayOfWeek day) =>
        Days == EveryDay || day is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    public static void EnsureValid(NotificationQuietHours quietHours)
    {
        ArgumentNullException.ThrowIfNull(quietHours);
        if (!AllDays.Contains(quietHours.Days, StringComparer.Ordinal))
        {
            throw new BusinessRuleException(
                CollaborationRuleCodes.Collaboration_NotificationPreference_InvalidQuietHours,
                $"'{quietHours.Days}' is not a quiet hours day set (weekdays or every-day).");
        }

        if (quietHours.From == quietHours.To || quietHours.From.Second != 0 || quietHours.To.Second != 0
            || quietHours.From.Minute % 15 != 0 || quietHours.To.Minute % 15 != 0)
        {
            throw new BusinessRuleException(
                CollaborationRuleCodes.Collaboration_NotificationPreference_InvalidQuietHours,
                "Quiet hours start and end on a quarter hour and are not the same time.");
        }
    }
}
