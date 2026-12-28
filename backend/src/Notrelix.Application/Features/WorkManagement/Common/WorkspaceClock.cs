using System.Globalization;
using Notrelix.Application.Features.Workspaces.Public.Settings;

namespace Notrelix.Application.Features.WorkManagement.Common;

/// <summary>The ways a date may be written: as a day, as a time that names no zone, or as an instant.</summary>
public sealed record DateForms(string[] Day, string[] Local, string[] Instant)
{
    public static readonly DateForms Iso = new(
        ["yyyy-MM-dd"],
        ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"],
        ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"]);

    /// <summary>What a person may type into a file, besides the ISO forms.</summary>
    public static readonly DateForms File = new(
        [.. Iso.Day, "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy", "d.M.yyyy"],
        [.. Iso.Local, "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm", "d/M/yyyy H:mm"],
        Iso.Instant);
}

/// <summary>
/// The wall clock of a Workspace. An Item's start and due are moments, so one that is written without a zone (in a
/// file, or by an API caller) is read on this clock, and a file shows them on it.
/// </summary>
public sealed class WorkspaceClock(TimeZoneInfo zone)
{
    /// <summary>The time of a due of which only the day is given, as in the date pickers and the calendar.</summary>
    public static readonly TimeOnly DueTime = new(17, 0);

    public static readonly WorkspaceClock Default = new(TimeZoneInfo.FindSystemTimeZoneById(WorkspaceProfile.DefaultTimeZone));

    public string TimeZone => zone.Id;

    public static WorkspaceClock? Find(string timeZoneId) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone) ? new WorkspaceClock(zone) : null;

    public static WorkspaceClock Of(string timeZoneId) => Find(timeZoneId) ?? Default;

    public static async Task<WorkspaceClock> ReadAsync(IWorkspaceTimeZoneFacts? timeZones, Guid workspaceId, CancellationToken ct) =>
        timeZones is null ? Default : Of(await timeZones.GetAsync(workspaceId, ct));

    /// <summary>The same instant, as this clock shows it.</summary>
    public DateTimeOffset Show(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, zone);

    /// <summary>
    /// Reads a due: a value with <c>Z</c> or an offset keeps its instant, a time without a zone is this clock's, and a
    /// day alone ends at <see cref="DueTime"/>. The result is in UTC.
    /// </summary>
    public bool TryReadDue(string text, DateForms forms, out DateTimeOffset due)
    {
        due = default;
        if (TryExact(text, forms.Day, out var day)) due = InstantOf(day.Date + DueTime.ToTimeSpan());
        else if (TryExact(text, forms.Local, out var local)) due = InstantOf(local);
        else if (!TryInstant(text, forms, out due)) return false;
        due = due.ToUniversalTime();
        return InRange(due.Year);
    }

    /// <summary>Reads the day of a Date field: the day as it is written, which no zone moves.</summary>
    public static bool TryReadDay(string text, DateForms forms, out DateOnly day)
    {
        day = default;
        if (TryExact(text, [.. forms.Day, .. forms.Local], out var written)) day = DateOnly.FromDateTime(written);
        else if (TryInstant(text, forms, out var instant)) day = DateOnly.FromDateTime(instant.DateTime);
        else return false;
        return InRange(day.Year);
    }

    /// <summary>A time the clock skips in spring is read with the offset from before the change; one it shows twice in autumn is the first.</summary>
    private DateTimeOffset InstantOf(DateTime local) =>
        new(local, zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local));

    private static bool InRange(int year) => year is >= 1900 and <= 2200;

    private static bool TryExact(string text, string[] forms, out DateTime value) =>
        DateTime.TryParseExact(text.Trim(), forms, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    private static bool TryInstant(string text, DateForms forms, out DateTimeOffset value) =>
        DateTimeOffset.TryParseExact(text.Trim(), forms.Instant, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out value);
}
