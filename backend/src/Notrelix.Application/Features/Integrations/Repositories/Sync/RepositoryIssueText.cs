using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Notrelix.Application.Features.Integrations.Repositories.Sync;

/// <summary>An issue as the provider holds it. Its text is untrusted until cleaned.</summary>
public sealed record RepositoryIssue(int Number, string Title, string? Body, bool Closed, DateTimeOffset UpdatedAt,
    DateTimeOffset CreatedAt = default);

/// <summary>Provider text made safe to keep: no control characters, no HTML, bounded length.</summary>
public static partial class RepositoryIssueText
{
    [GeneratedRegex(@"<!--.*?(-->|$)", RegexOptions.Singleline, 1000)]
    private static partial Regex Comments();

    [GeneratedRegex(@"<(script|style)\b[^<>]*>.*?(</\1\s*>|$)", RegexOptions.Singleline | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Scripts();

    // Known element names only, so that "List<string>" in a code sample survives.
    [GeneratedRegex(@"</?(a|abbr|audio|b|blockquote|body|br|button|center|code|del|details|div|em|embed|font|form|h[1-6]|head|hr|html|i|iframe|img|input|ins|kbd|li|link|math|meta|object|ol|p|picture|pre|q|s|samp|script|source|span|strike|strong|style|sub|summary|sup|svg|table|tbody|td|template|textarea|tfoot|th|thead|tr|tt|u|ul|var|video)(\s[^<>]*)?/?>", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Tags();

    public static string Title(string? value, int max)
        => Cut(new string((value ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim(), max);

    /// <summary>How often removal is repeated, so a tag split by another tag cannot reassemble.</summary>
    private const int MaxPasses = 3;

    public static string Body(string? value, int max)
    {
        // Bounded before any pattern runs: the text is a stranger's and may be built to be slow to clean.
        var text = Cut(Plain(value), max * 2);
        try
        {
            for (var pass = 0; pass < MaxPasses; pass++)
            {
                var before = text;
                text = Tags().Replace(Scripts().Replace(Comments().Replace(text, string.Empty), string.Empty), string.Empty);
                if (text == before) return Cut(text.Trim(), max);
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // Falls through to removing every bracket.
        }

        return Cut(text.Replace("<", string.Empty).Replace(">", string.Empty).Trim(), max);
    }

    /// <summary>True when the cleaned text holds less than the provider's, which must then never be overwritten.</summary>
    public static bool Lossy(string? provider, string cleaned) => Plain(provider).Trim() != cleaned;

    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>The issue of a delivery, or null for one without a usable issue (a pull request, a ping).</summary>
    public static (string Action, RepositoryIssue Issue)? Read(string rawBody)
    {
        try
        {
            using var document = JsonDocument.Parse(rawBody);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("action", out var action) && action.ValueKind == JsonValueKind.String
                && root.TryGetProperty("issue", out var element) && Issue(element) is { } issue
                    ? (action.GetString()!, issue)
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static RepositoryIssue? Issue(JsonElement issue)
    {
        if (issue.ValueKind != JsonValueKind.Object || issue.TryGetProperty("pull_request", out _)
            || !issue.TryGetProperty("number", out var number) || number.ValueKind != JsonValueKind.Number
            || !number.TryGetInt32(out var value) || value <= 0)
            return null;
        string? Text(string name) =>
            issue.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        DateTimeOffset Time(string name) =>
            issue.TryGetProperty(name, out var at) && at.ValueKind == JsonValueKind.String
                && at.TryGetDateTimeOffset(out var parsed) ? parsed.ToUniversalTime() : default;
        return new RepositoryIssue(
            value, Text("title") ?? string.Empty, Text("body"), Text("state") == "closed", Time("updated_at"), Time("created_at"));
    }

    private static string Plain(string? value)
        => new((value ?? string.Empty).Replace("\r\n", "\n").Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray());

    private static string Cut(string value, int max)
    {
        if (value.Length <= max) return value;
        var end = char.IsHighSurrogate(value[max - 1]) ? max - 1 : max;
        return value[..end].TrimEnd();
    }
}
