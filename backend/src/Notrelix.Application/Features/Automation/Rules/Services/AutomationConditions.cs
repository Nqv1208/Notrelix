using System.Text.Json;
using Notrelix.Application.Features.Automation.Ports.WorkManagement;
using Notrelix.Application.Features.Workspaces.Public.Teams;

namespace Notrelix.Application.Features.Automation.Rules.Services;

/// <summary>
/// One node of a rule's condition tree: a group (<c>all</c> or <c>any</c> of its <see cref="Items"/>) or one test on the
/// triggering item, the person who caused the trigger, or the time.
/// </summary>
public sealed record AutomationCondition(
    string Kind,
    Guid? GroupId = null,
    Guid? OptionId = null,
    Guid? FieldId = null,
    string? ValueJson = null,
    Guid? UserId = null,
    Guid? TeamId = null,
    string? Since = null,
    int Days = 0,
    IReadOnlyList<AutomationCondition>? Items = null)
{
    public IReadOnlyList<AutomationCondition> Children => Items ?? [];

    /// <summary>Every test of the tree with the position of the top-level entry that holds it.</summary>
    public IEnumerable<(int Index, AutomationCondition Condition)> Tests() =>
        Children.SelectMany((child, index) => child.Items is null
            ? [(index, child)]
            : child.Items.Select(inner => (index, inner)));
}

/// <summary>
/// A rule's optional conditions, read from the triggering item when the rule runs. The stored form is
/// <c>{"all":[…]}</c> or <c>{"any":[…]}</c>; an entry is a test or one nested <c>all</c>/<c>any</c> group (one level only).
/// Tests: <c>{"type":"group","groupId":"…"}</c>, <c>{"type":"status","optionId":"…"}</c>,
/// <c>{"type":"field","fieldId":"…","value":…}</c>, <c>{"type":"actor","userId":"…"}</c> (that person caused the trigger),
/// <c>{"type":"team","teamId":"…"}</c> (the person who caused it is in that team now) and
/// <c>{"type":"elapsed","since":"created"|"due","days":n}</c> (at least n days have passed since then).
/// </summary>
public static class AutomationConditions
{
    public const int MaxConditions = 10;
    public const int MaxElapsedDays = 3650;

    public static bool TryParse(string? json, out AutomationCondition root)
    {
        root = new("all", Items: []);
        if (string.IsNullOrWhiteSpace(json)) return true;
        try
        {
            using var document = JsonDocument.Parse(json);
            var count = 0;
            if (Group(document.RootElement, nested: false, ref count) is not { } parsed) return false;
            root = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static AutomationCondition? Group(JsonElement element, bool nested, ref int count)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        var any = element.TryGetProperty("any", out var list);
        if (any == element.TryGetProperty("all", out var all)) return null;
        if (!any) list = all;
        // An empty nested group would be always true or never true; the author meant neither.
        if (list.ValueKind != JsonValueKind.Array || (nested && list.GetArrayLength() == 0)) return null;

        var items = new List<AutomationCondition>();
        foreach (var entry in list.EnumerateArray())
        {
            var isGroup = entry.ValueKind == JsonValueKind.Object
                && (entry.TryGetProperty("all", out _) || entry.TryGetProperty("any", out _));
            var item = isGroup
                ? nested ? null : Group(entry, nested: true, ref count)
                : ++count > MaxConditions ? null : Test(entry);
            if (item is null) return null;
            items.Add(item);
        }

        return new(any ? "any" : "all", Items: items);
    }

    private static AutomationCondition? Test(JsonElement element) => Str(element, "type") switch
    {
        "group" when Id(element, "groupId") is { } group => new("group", GroupId: group),
        "status" when Id(element, "optionId") is { } option => new("status", OptionId: option),
        "field" when Id(element, "fieldId") is { } field && element.TryGetProperty("value", out var value)
            => new("field", FieldId: field, ValueJson: value.GetRawText()),
        "actor" when Id(element, "userId") is { } user => new("actor", UserId: user),
        "team" when Id(element, "teamId") is { } team => new("team", TeamId: team),
        "elapsed" when Str(element, "since") is "created" or "due"
            && element.TryGetProperty("days", out var days) && days.ValueKind == JsonValueKind.Number
            && days.TryGetInt32(out var n) && n is >= 0 and <= MaxElapsedDays
            => new("elapsed", Since: Str(element, "since"), Days: n),
        _ => null,
    };

    /// <summary>
    /// Whether the conditions hold for the item. <paramref name="actorUserId"/> is who caused the trigger (null: nobody, so
    /// no actor or team test holds). Team membership is read now; without the port a team test never holds.
    /// </summary>
    public static async Task<bool> HoldsAsync(
        AutomationCondition root,
        WorkActionItemFacts facts,
        Guid? actorUserId,
        DateTimeOffset now,
        Guid workspaceId,
        ITeamMembershipFacts? teams,
        CancellationToken cancellationToken)
    {
        var named = root.Tests().Where(t => t.Condition.Kind == "team").Select(t => t.Condition.TeamId!.Value).ToHashSet();
        IReadOnlyCollection<Guid> actorTeams = [];
        if (named.Count > 0 && actorUserId is { } actor && teams is not null)
            actorTeams = await teams.CurrentTeamIdsAsync(workspaceId, actor, named, cancellationToken);

        bool Holds(AutomationCondition condition) => condition.Kind switch
        {
            "all" => condition.Children.All(Holds),
            "any" => condition.Children.Count == 0 || condition.Children.Any(Holds),
            "group" => facts.GroupId == condition.GroupId,
            "status" => facts.StatusOptionId == condition.OptionId,
            "field" => facts.FieldValues.TryGetValue(condition.FieldId!.Value, out var actual)
                && Canonical(actual) == Canonical(condition.ValueJson!),
            "actor" => actorUserId == condition.UserId,
            "team" => actorTeams.Contains(condition.TeamId!.Value),
            "elapsed" => (condition.Since == "due" ? facts.DueAt : facts.CreatedAt) is { } since
                && now - since >= TimeSpan.FromDays(condition.Days),
            _ => false,
        };

        return Holds(root);
    }

    private static string Canonical(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.String
                ? document.RootElement.GetString()!
                : document.RootElement.GetRawText();
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private static string? Str(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static Guid? Id(JsonElement element, string name) =>
        Guid.TryParse(Str(element, name), out var id) && id != Guid.Empty ? id : null;
}
