using System.Globalization;
using System.Text.Json;

namespace Notrelix.Domain.Automation.Scheduled;

public enum ScheduleRepeat
{
    Daily,
    Weekly,
}

/// <summary>
/// What a missed occurrence does when the scheduler was down at its time: <c>catch-up</c> runs the rule once
/// for the missed occurrence (never a burst), <c>skip</c> runs nothing for it.
/// </summary>
public enum ScheduleMissedPolicy
{
    CatchUp,
    Skip,
}

/// <summary>
/// The ScheduleTrigger configuration the runtime can run: a daily or weekly fixed local time in an IANA zone,
/// as the board automation editor sends it (<c>repeat</c>, <c>time</c>, <c>timeZone</c>, <c>days</c>, <c>missed</c>).
/// Days are ISO weekdays (1 = Monday, 7 = Sunday). Cron, interval and one-time schedules are refused: nothing
/// in the runtime runs them, and a rule that can never fire is not saved.
/// </summary>
public sealed class ScheduleTriggerConfiguration
{
    private ScheduleTriggerConfiguration(
        ScheduleRepeat repeat,
        TimeOnly time,
        string timeZoneId,
        IReadOnlyList<int> days,
        ScheduleMissedPolicy missed)
    {
        Repeat = repeat;
        Time = time;
        TimeZoneId = timeZoneId;
        Days = days;
        Missed = missed;
    }

    public ScheduleRepeat Repeat { get; }
    public TimeOnly Time { get; }
    public string TimeZoneId { get; }

    /// <summary>ISO weekdays, ascending and distinct. Empty for a daily schedule.</summary>
    public IReadOnlyList<int> Days { get; }

    public ScheduleMissedPolicy Missed { get; }

    /// <summary>The schedule shape without the missed-run policy, e.g. <c>daily@09:00</c> or <c>weekly:1,3,5@09:00</c>.</summary>
    public string Canonical
    {
        get
        {
            var clock = Time.ToString("HH:mm", CultureInfo.InvariantCulture);
            return Repeat == ScheduleRepeat.Daily
                ? $"daily@{clock}"
                : $"weekly:{string.Join(",", Days)}@{clock}";
        }
    }

    public ScheduleDefinition ToDefinition() => ScheduleDefinition.Create(Canonical, TimeZoneId);

    /// <summary>Parses and validates the trigger configuration; throws a business rule failure when it is not runnable.</summary>
    public static ScheduleTriggerConfiguration Parse(string? configuration)
    {
        if (!TryParse(configuration, out var parsed, out var reason))
            throw new BusinessRuleException(AutomationRuleCodes.Automation_TriggerValidator_InvalidScheduleTriggerJson, reason!);
        return parsed!;
    }

    public static bool TryParse(string? configuration, out ScheduleTriggerConfiguration? parsed, out string? reason)
    {
        parsed = null;
        reason = null;
        if (string.IsNullOrWhiteSpace(configuration))
        {
            reason = "ScheduleTrigger requires a configuration with 'repeat', 'time' and 'timeZone'.";
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(configuration);
        }
        catch (JsonException ex)
        {
            reason = $"Invalid ScheduleTrigger configuration JSON: {ex.Message}";
            return false;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                reason = "ScheduleTrigger configuration must be a JSON object.";
                return false;
            }

            if (root.TryGetProperty("cron", out _) || root.TryGetProperty("interval", out _))
            {
                reason = "Cron and interval schedules cannot run yet; choose daily or weekly.";
                return false;
            }

            var repeat = StringProperty(root, "repeat");
            ScheduleRepeat repeatKind;
            switch (repeat)
            {
                case "daily": repeatKind = ScheduleRepeat.Daily; break;
                case "weekly": repeatKind = ScheduleRepeat.Weekly; break;
                case "date":
                    reason = "One-time schedules cannot run yet; choose daily or weekly.";
                    return false;
                default:
                    reason = "ScheduleTrigger 'repeat' must be daily or weekly.";
                    return false;
            }

            if (!TimeOnly.TryParseExact(StringProperty(root, "time"), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                reason = "ScheduleTrigger 'time' must be a local time as HH:mm.";
                return false;
            }

            var zoneId = StringProperty(root, "timeZone");
            if (!IsKnownZone(zoneId))
            {
                reason = "ScheduleTrigger 'timeZone' must be a known IANA time zone.";
                return false;
            }

            var days = new List<int>();
            if (repeatKind == ScheduleRepeat.Weekly)
            {
                if (!root.TryGetProperty("days", out var daysElement) || daysElement.ValueKind != JsonValueKind.Array)
                {
                    reason = "A weekly ScheduleTrigger needs 'days' as ISO weekdays 1 (Monday) to 7 (Sunday).";
                    return false;
                }

                foreach (var element in daysElement.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var day) || day is < 1 or > 7)
                    {
                        reason = "A weekly ScheduleTrigger 'days' entry must be an ISO weekday from 1 to 7.";
                        return false;
                    }

                    if (!days.Contains(day)) days.Add(day);
                }

                if (days.Count == 0)
                {
                    reason = "A weekly ScheduleTrigger needs at least one day.";
                    return false;
                }

                days.Sort();
            }

            var missed = ScheduleMissedPolicy.CatchUp;
            var missedText = root.TryGetProperty("missed", out _) ? StringProperty(root, "missed") : "catch-up";
            switch (missedText)
            {
                case "catch-up": missed = ScheduleMissedPolicy.CatchUp; break;
                case "skip": missed = ScheduleMissedPolicy.Skip; break;
                default:
                    reason = "ScheduleTrigger 'missed' must be catch-up or skip.";
                    return false;
            }

            parsed = new ScheduleTriggerConfiguration(repeatKind, time, zoneId, days, missed);
            return true;
        }
    }

    private static string StringProperty(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!.Trim()
            : string.Empty;

    private static bool IsKnownZone(string zoneId)
    {
        if (zoneId.Length == 0) return false;
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(zoneId);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }
}
