using System.Text.Json;
using Notrelix.Domain.Analytics.Metrics;

namespace Notrelix.Domain.Analytics.Widgets;

/// <summary>
/// The stored versions of a widget config and what each one means. Schema 1 has no <c>schemaVersion</c> and no Metric
/// version: it reads as the first released version of the widget's Metric. Schema 2 names the Metric version the widget
/// shows. Old rows are never rewritten by a reader; every reader goes through <see cref="Read"/>, so mixed rows load alike.
/// </summary>
public static class WidgetConfigSchema
{
    public const int Current = 2;
    public const int FirstMetricVersion = 1;

    /// <summary>The Metric version a stored config shows, whatever its schema version.</summary>
    public static int MetricVersionOf(JsonElement root)
    {
        var schema = SchemaVersionOf(root);
        return schema >= 2 && root.TryGetProperty("metricVersion", out var v) && v.TryGetInt32(out var n) ? n : FirstMetricVersion;
    }

    public static int SchemaVersionOf(JsonElement root) =>
        root.TryGetProperty("schemaVersion", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 1;

    /// <summary>The config as the current schema: a schema 1 row gains the schema and the Metric version it implied.</summary>
    public static JsonElement Read(JsonValue stored)
    {
        using var document = JsonDocument.Parse(stored.Value);
        var root = document.RootElement;
        var schema = SchemaVersionOf(root);
        if (schema is < 1 or > Current)
            throw new InvalidOperationException($"Widget config schema {schema} is not known (current is {Current}).");

        var upgraded = new Dictionary<string, JsonElement>();
        foreach (var property in root.EnumerateObject())
            upgraded[property.Name] = property.Value.Clone();
        upgraded["schemaVersion"] = JsonSerializer.SerializeToElement(Current);
        upgraded["metricVersion"] = JsonSerializer.SerializeToElement(MetricVersionOf(root));
        return JsonSerializer.SerializeToElement(upgraded);
    }

    /// <summary>The error of a config's schema and Metric version, or null when both are known and released.</summary>
    public static string? Validate(WidgetType type, JsonElement root, MetricRegistry? registry = null)
    {
        var hasSchema = root.TryGetProperty("schemaVersion", out var schemaEl);
        if (hasSchema && (schemaEl.ValueKind != JsonValueKind.Number || !schemaEl.TryGetInt32(out var schema) || schema is < 1 or > Current))
            return $"'schemaVersion' must be 1 to {Current}.";

        var hasMetric = root.TryGetProperty("metricVersion", out var metricEl);
        if (!hasMetric) return null;
        if (SchemaVersionOf(root) < 2) return "'metricVersion' needs 'schemaVersion' 2.";
        if (metricEl.ValueKind != JsonValueKind.Number || !metricEl.TryGetInt32(out var version))
            return "'metricVersion' must be a whole number.";
        return (registry ?? MetricCatalog.Registry).Find(MetricCatalog.IdOf(type), version) is null
            ? $"'metricVersion' {version} is not a released version of '{MetricCatalog.IdOf(type)}'."
            : null;
    }
}
