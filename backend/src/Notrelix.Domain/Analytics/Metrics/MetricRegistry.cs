using System.Text.RegularExpressions;
using Notrelix.Domain.Analytics.Sources;

namespace Notrelix.Domain.Analytics.Metrics;

public enum MetricRegistration
{
    Added,
    NoOp
}

/// <summary>
/// The released Metrics. <see cref="Register"/> validates the frozen shape: every field present (a definition without
/// a zero rule is refused), a source that was admitted, one owner per id, and a released <c>id:vN</c> is immutable - registering it again with
/// the same fields is a no-op, with another meaning is refused (the change needs a new version).
/// </summary>
public sealed class MetricRegistry
{
    private static readonly Regex IdShape = new("^[a-z][a-z0-9]*(-[a-z0-9]+)*$", RegexOptions.Compiled);
    private static readonly HashSet<string> Units = ["count", "percent", "seconds"];

    private readonly AnalyticalSourceRegistry _sources;
    private readonly Dictionary<string, MetricDefinition> _byKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _ownerById = new(StringComparer.Ordinal);

    public MetricRegistry(AnalyticalSourceRegistry sources) => _sources = sources;

    public MetricRegistration Register(MetricDefinition definition)
    {
        Validate(definition);

        if (_ownerById.TryGetValue(definition.Id, out var owner) && owner != definition.Owner)
            throw new InvalidOperationException($"Metric '{definition.Id}' is owned by '{owner}', not '{definition.Owner}'.");

        if (_byKey.TryGetValue(definition.Key, out var released))
        {
            if (released.SameMeaningAs(definition)) return MetricRegistration.NoOp;
            throw new InvalidOperationException($"Metric '{definition.Key}' is released; a changed meaning needs a new version.");
        }

        _byKey[definition.Key] = definition;
        _ownerById[definition.Id] = definition.Owner;
        return MetricRegistration.Added;
    }

    /// <summary>Every released definition, by id then version.</summary>
    public IReadOnlyList<MetricDefinition> Released() =>
        _byKey.Values.OrderBy(d => d.Id, StringComparer.Ordinal).ThenBy(d => d.Version).ToList();

    public MetricDefinition? Find(string id, int version) => _byKey.GetValueOrDefault($"{id}:v{version}");

    /// <summary>The newest version of each id: what a new widget may pick.</summary>
    public IReadOnlyList<MetricDefinition> Latest() =>
        Released().GroupBy(d => d.Id).Select(g => g.MaxBy(d => d.Version)!).ToList();

    private void Validate(MetricDefinition d)
    {
        if (!IdShape.IsMatch(d.Id ?? "")) throw new ArgumentException($"Metric id '{d.Id}' must be kebab-case.", nameof(d));
        if (d.Version < 1) throw new ArgumentException("A Metric version starts at 1.", nameof(d));
        if (!Units.Contains(d.Unit ?? "")) throw new ArgumentException($"Metric '{d.Id}' has no known unit.", nameof(d));
        if (_sources.Find(d.Source) is null) throw new ArgumentException($"Metric '{d.Id}' names '{d.Source}', which is not an admitted source.", nameof(d));
        if (!Enum.IsDefined(d.Freshness)) throw new ArgumentException($"Metric '{d.Id}' has no freshness mode.", nameof(d));
        if (d.Filters is null) throw new ArgumentException($"Metric '{d.Id}' must list its filters (empty when it has none).", nameof(d));

        Require(d.Id, nameof(d.Owner), d.Owner);
        Require(d.Id, nameof(d.Name), d.Name);
        Require(d.Id, nameof(d.Meaning), d.Meaning);
        Require(d.Id, nameof(d.Scope), d.Scope);
        Require(d.Id, nameof(d.Aggregation), d.Aggregation);
        Require(d.Id, nameof(d.TimeBasis), d.TimeBasis);
        Require(d.Id, nameof(d.TimeZone), d.TimeZone);
        Require(d.Id, nameof(d.ZeroRule), d.ZeroRule);
        Require(d.Id, nameof(d.AuthorizationRule), d.AuthorizationRule);
    }

    private static void Require(string id, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"Metric '{id}' needs {field}.");
    }
}
