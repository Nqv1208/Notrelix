using System.Text.Json;

namespace Notrelix.Application.Features.Integrations.Repositories;

public static class RepositoryEventKinds
{
    /// <summary>The events a linked repository delivers; Automation's trigger accepts the same list (a test keeps them equal).</summary>
    public static IReadOnlyList<string> All { get; } =
        ["issue.opened", "issue.edited", "issue.closed", "issue.reopened", "comment.created"];

    /// <summary>The offered event type of a GitHub delivery, or null for one Notrelix does not act on (a ping, a pull request).</summary>
    public static string? Of(string providerEventName, string rawBody)
    {
        try
        {
            using var document = JsonDocument.Parse(rawBody);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("action", out var a)
                || a.ValueKind != JsonValueKind.String || !root.TryGetProperty("issue", out var issue)
                || issue.ValueKind != JsonValueKind.Object || issue.TryGetProperty("pull_request", out _))
                return null;
            var action = a.GetString();
            return providerEventName switch
            {
                "issues" when action is "opened" or "edited" or "closed" or "reopened" => "issue." + action,
                "issue_comment" when action is "created" => "comment.created",
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
