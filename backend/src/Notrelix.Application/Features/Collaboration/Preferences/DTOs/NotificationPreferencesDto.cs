using Notrelix.Domain.Collaboration.Preferences;

namespace Notrelix.Application.Features.Collaboration.Preferences.DTOs;

/// <summary>One type to change in an update; a null channel keeps its current value.</summary>
public sealed record NotificationPreferenceRowChange(string Type, bool? InApp, bool? Email);

/// <summary>One notification type with its value on each channel.</summary>
public sealed record NotificationPreferenceRowDto(string Type, bool InApp, bool Email);

/// <summary>Daily quiet hours: times are "HH:mm" in the person's profile time zone; days is "weekdays" or "every-day".</summary>
public sealed record NotificationQuietHoursDto(bool Enabled, string From, string To, string Days)
{
    public static NotificationQuietHoursDto Of(NotificationQuietHours quiet) => new(
        quiet.Enabled,
        quiet.From.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        quiet.To.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        quiet.Days);
}

/// <summary>
/// The caller's notification preference matrix, the same in every Workspace: one row per notification type in the
/// canonical order, the effective value on each channel (an explicit choice, else the default).
/// <paramref name="PausedUntil"/> is the end of a running pause (email held; null when none or already over).
/// <paramref name="Version"/> is 0 until the first change is saved and is the expected version of the next update.
/// </summary>
public sealed record NotificationPreferencesDto(
    long Version, IReadOnlyList<NotificationPreferenceRowDto> Rows, NotificationQuietHoursDto QuietHours, DateTimeOffset? PausedUntil = null)
{
    public static NotificationPreferencesDto From(NotificationPreferenceSet? set, DateTimeOffset now) => new(
        set?.Version ?? 0,
        [.. NotificationTypes.All.Select(type => new NotificationPreferenceRowDto(
            type,
            Value(set, type, NotificationChannels.InApp),
            Value(set, type, NotificationChannels.Email)))],
        NotificationQuietHoursDto.Of(set?.QuietHours ?? NotificationQuietHours.Default),
        set?.PausedUntil is { } until && until > now ? until : null);

    private static bool Value(NotificationPreferenceSet? set, string type, string channel) =>
        set?.IsEnabled(type, channel) ?? NotificationPreferenceDefaults.IsEnabled(type, channel);
}
