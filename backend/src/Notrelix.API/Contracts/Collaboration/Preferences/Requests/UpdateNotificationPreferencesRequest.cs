namespace Notrelix.API.Contracts.Collaboration.Preferences.Requests;

/// <param name="Type">A notification type code: assigned, mention, approval, overdue, watching, invitation or digest.</param>
/// <param name="InApp">The in-app channel for this type; omitted keeps its value.</param>
/// <param name="Email">The email channel for this type; omitted keeps its value.</param>
public record NotificationPreferenceRowRequest(string Type, bool? InApp, bool? Email);

/// <param name="Enabled">Whether quiet hours are on; required.</param>
/// <param name="From">Start, "HH:mm" on a quarter hour, in the caller's profile time zone; required.</param>
/// <param name="To">End, "HH:mm" on a quarter hour; before From runs over midnight; required.</param>
/// <param name="Days">"weekdays" or "every-day": the days a window starts on; required.</param>
public record NotificationQuietHoursRequest(bool? Enabled, string? From, string? To, string? Days);

/// <param name="Until">When the pause ends, an ISO 8601 instant in the future and within 90 days; null clears the pause.</param>
public record NotificationPauseRequest(DateTimeOffset? Until);

/// <param name="ExpectedVersion">The <c>version</c> of the last read (0 when nothing was saved); required.</param>
/// <param name="Rows">The types to change, each with the channels to set; at least one row unless quiet hours or a pause are given.</param>
/// <param name="QuietHours">The daily quiet hours to set; omitted keeps them.</param>
/// <param name="Pause">The pause to set (a null until clears it); omitted keeps it.</param>
public record UpdateNotificationPreferencesRequest(
    long? ExpectedVersion, IReadOnlyList<NotificationPreferenceRowRequest>? Rows, NotificationQuietHoursRequest? QuietHours = null,
    NotificationPauseRequest? Pause = null);
