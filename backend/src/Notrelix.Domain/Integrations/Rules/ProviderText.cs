using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Notrelix.Domain.Integrations.Rules;

/// <summary>Why a provider text was changed or dropped; the text itself is never echoed.</summary>
public enum ProviderTextIssue
{
    None = 0,

    /// <summary>Markup was removed.</summary>
    MarkupStripped,

    /// <summary>The text was cut at the length limit.</summary>
    Truncated,

    /// <summary>Nothing readable was left, so the text is dropped.</summary>
    Dropped,
}

/// <summary>The plain text of a provider value (null when dropped) and why it changed.</summary>
public readonly record struct ProviderTextResult(string? Text, ProviderTextIssue Issue);

/// <summary>
/// The anti-corruption rule for text a provider sends (a title, a description, an account name): it is
/// length-limited and kept as plain text, never as markup, so no later screen, notification or export can
/// run it. Invalid content is dropped with a reason and the event it came with still maps (UC-INT-H08).
/// Attendee or sender addresses in provider text are text only: no code path reads them as workspace members.
/// </summary>
public static partial class ProviderText
{
    public const int TitleMaxLength = 256;
    public const int DescriptionMaxLength = 4000;

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?(</\1\s*>|$)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex(@"<!--.*?(-->|$)", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"</?[a-zA-Z!?][^>]*>?")]
    private static partial Regex Tag();

    /// <summary>Strips markup, decodes entities once, removes control characters, collapses blanks and limits the length.</summary>
    public static ProviderTextResult Plain(string? raw, int maxLength = TitleMaxLength)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new(null, ProviderTextIssue.None);

        var stripped = Tag().Replace(Comment().Replace(ScriptOrStyle().Replace(raw, " "), " "), " ");
        var hadMarkup = stripped != raw;

        var decoded = WebUtility.HtmlDecode(stripped);
        var clean = new StringBuilder(decoded.Length);
        var space = false;
        foreach (var ch in decoded)
        {
            if (char.IsControl(ch) && !char.IsWhiteSpace(ch)) continue;
            if (char.IsWhiteSpace(ch) || ch == '\u200B' || ch == '\uFEFF')
            {
                space = clean.Length > 0;
                continue;
            }

            if (space) clean.Append(' ');
            space = false;
            clean.Append(ch);
        }

        if (clean.Length == 0) return new(null, ProviderTextIssue.Dropped);

        if (clean.Length > maxLength)
        {
            var end = maxLength;
            if (char.IsHighSurrogate(clean[end - 1])) end--;
            return new(clean.ToString(0, end), ProviderTextIssue.Truncated);
        }

        return new(clean.ToString(), hadMarkup ? ProviderTextIssue.MarkupStripped : ProviderTextIssue.None);
    }
}
