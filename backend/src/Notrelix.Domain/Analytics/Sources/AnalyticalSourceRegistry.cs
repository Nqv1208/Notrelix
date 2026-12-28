using System.Text.RegularExpressions;

namespace Notrelix.Domain.Analytics.Sources;

/// <summary>
/// The admitted sources. <see cref="Admit"/> refuses a source that leaves a question open: who owns it, what identifies a fact,
/// which tenant scope it has, how a correction arrives, and what a deletion does.
/// </summary>
public sealed class AnalyticalSourceRegistry
{
    private static readonly Regex IdShape = new("^[a-z][a-z0-9-]*\\.[a-z][a-z0-9-]*$", RegexOptions.Compiled);

    private readonly Dictionary<string, AnalyticalSource> _byId = new(StringComparer.Ordinal);

    public void Admit(AnalyticalSource source)
    {
        if (!IdShape.IsMatch(source.Id ?? "")) throw new ArgumentException($"Source id '{source.Id}' must be 'context.facts'.", nameof(source));
        Require(source.Id!, nameof(source.Owner), source.Owner);
        Require(source.Id!, nameof(source.Identity), source.Identity);
        Require(source.Id!, nameof(source.Scope), source.Scope);
        Require(source.Id!, nameof(source.Correction), source.Correction);
        Require(source.Id!, nameof(source.Deletion), source.Deletion);
        if (!Enum.IsDefined(source.Kind)) throw new ArgumentException($"Source '{source.Id}' needs Kind.", nameof(source));
        if (!Enum.IsDefined(source.Security)) throw new ArgumentException($"Source '{source.Id}' needs Security.", nameof(source));
        if (source.Contracts is not { Count: > 0 } || source.Contracts.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException($"Source '{source.Id}' names no public contract.", nameof(source));

        if (!_byId.TryAdd(source.Id!, source))
            throw new InvalidOperationException($"Source '{source.Id}' is already admitted.");
    }

    /// <summary>Every admitted source, by id.</summary>
    public IReadOnlyList<AnalyticalSource> Admitted() => _byId.Values.OrderBy(s => s.Id, StringComparer.Ordinal).ToList();

    public AnalyticalSource? Find(string? id) => id is null ? null : _byId.GetValueOrDefault(id);

    private static void Require(string id, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"Source '{id}' needs {field}.");
    }
}
