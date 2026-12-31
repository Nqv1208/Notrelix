using System.Text.Json;

namespace Notrelix.Domain.Automation.RulesEngine;

/// <summary>UC-AUT-B08: <c>{"repositoryId":"…","event":"issue.opened"}</c>. Both are required; anything else never matches.</summary>
public static class ProviderEventTrigger
{
    public const string Type = "ProviderEvent";

    /// <summary>The events a linked GitHub repository delivers.</summary>
    public static IReadOnlyList<string> Events { get; } =
        ["issue.opened", "issue.edited", "issue.closed", "issue.reopened", "comment.created"];

    public static bool TryParse(string? configuration, out Guid repositoryId, out string eventKind)
    {
        repositoryId = default;
        eventKind = string.Empty;
        if (string.IsNullOrWhiteSpace(configuration)) return false;
        try
        {
            using var document = JsonDocument.Parse(configuration);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("repositoryId", out var id) || id.ValueKind != JsonValueKind.String
                || !Guid.TryParse(id.GetString(), out repositoryId)
                || !root.TryGetProperty("event", out var kind) || kind.ValueKind != JsonValueKind.String)
                return false;
            eventKind = kind.GetString()!;
            return Events.Contains(eventKind);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
