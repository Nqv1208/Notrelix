using System.Text.Json;
using Notrelix.Domain.Analytics.Widgets;

namespace Notrelix.Domain.Analytics.Dashboards;

/// <summary>
/// The one config contract of every widget kind: <c>{ "scope": { "boardIds": [uuid], "spaceIds": [uuid] }, "weeks": 4|8|12|26 }</c>,
/// stored as schema 1 (no <c>schemaVersion</c>) or schema 2 (<c>"schemaVersion": 2</c> plus <c>"metricVersion": n</c>, the released
/// Metric version the widget shows). A schema 1 row reads as Metric version 1 (see <see cref="WidgetConfigSchema"/>).
/// <c>scope</c> is required but may be empty (every board the viewer may read); both lists are optional. Unknown keys
/// at either level are refused, so a config never carries a field no reader understands.
/// </summary>
public static class WidgetConfigValidator
{
    public static readonly IReadOnlyList<int> AllowedWeeks = [4, 8, 12, 26];
    public const int MaxScopeIds = 20;

    public static (bool IsValid, string? Error) Validate(WidgetType type, JsonValue config)
    {
        if (!Enum.IsDefined(type))
            return (false, $"Unknown widget type '{type}'.");

        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(config.Value);
            root = document.RootElement.Clone();
        }
        catch (JsonException ex)
        {
            return (false, $"Invalid JSON config: {ex.Message}");
        }

        if (root.ValueKind != JsonValueKind.Object)
            return (false, "The config must be a JSON object.");

        foreach (var property in root.EnumerateObject())
        {
            if (property.Name is not ("scope" or "weeks" or "schemaVersion" or "metricVersion"))
                return (false, $"Unknown config key '{property.Name}'.");
        }

        var versionError = WidgetConfigSchema.Validate(type, root);
        if (versionError is not null) return (false, versionError);

        if (!root.TryGetProperty("weeks", out var weeksEl) || weeksEl.ValueKind != JsonValueKind.Number
            || !weeksEl.TryGetInt32(out var weeks) || !AllowedWeeks.Contains(weeks))
            return (false, $"'weeks' must be one of {string.Join(", ", AllowedWeeks)}.");

        if (!root.TryGetProperty("scope", out var scope) || scope.ValueKind != JsonValueKind.Object)
            return (false, "'scope' must be an object.");

        foreach (var property in scope.EnumerateObject())
        {
            if (property.Name is not ("boardIds" or "spaceIds"))
                return (false, $"Unknown scope key '{property.Name}'.");
            var error = ValidateIds(property.Name, property.Value);
            if (error is not null) return (false, error);
        }

        return (true, null);
    }

    private static string? ValidateIds(string name, JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array)
            return $"'{name}' must be a list of ids.";
        if (list.GetArrayLength() > MaxScopeIds)
            return $"'{name}' holds at most {MaxScopeIds} ids.";

        var seen = new HashSet<Guid>();
        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || !Guid.TryParse(entry.GetString(), out var id) || id == Guid.Empty)
                return $"'{name}' must hold valid ids.";
            if (!seen.Add(id))
                return $"'{name}' must not repeat an id.";
        }

        return null;
    }
}
