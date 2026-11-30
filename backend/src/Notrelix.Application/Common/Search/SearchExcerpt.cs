using System.Globalization;

namespace Notrelix.Application.Common.Search;

/// <summary>
/// A short plain-text excerpt of a text from the first place the typed text matches, matched the way
/// <see cref="SearchTextFolding"/> matches (no marks, any case): <see cref="Length"/> characters cut back to a
/// word, with "…" at a cut end, as the command palette's "khớp trong nội dung" note shows it. Plain text only.
/// </summary>
public static class SearchExcerpt
{
    public const int Length = 44;

    public static string Around(string text, string typed)
    {
        var needle = SearchTextFolding.Fold(SearchTextFolding.Clean(typed));
        var (folded, origin) = FoldWithMap(text);
        var found = needle.Length == 0 ? -1 : folded.IndexOf(needle, StringComparison.Ordinal);
        if (found < 0)
            return text.Length <= Length ? text : text[..Length].TrimEnd() + "…";

        var start = origin[found];
        var matchEnd = origin[found + needle.Length - 1] + 1;
        var end = Math.Min(text.Length, start + Length);
        if (end < text.Length)
        {
            var space = text.LastIndexOf(' ', end);
            if (space > matchEnd) end = space;
        }
        // Never split a surrogate pair or a mark from its letter.
        if (end < text.Length && char.IsLowSurrogate(text[end])) end++;
        while (end < text.Length && CharUnicodeInfo.GetUnicodeCategory(text[end]) == UnicodeCategory.NonSpacingMark) end++;

        return (start > 0 ? "…" : string.Empty) + text[start..end].Trim() + (end < text.Length ? "…" : string.Empty);
    }

    /// <summary>The folded text and, for each folded character, where it sits in the original.</summary>
    private static (string Folded, int[] Origin) FoldWithMap(string text)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        var origin = new List<int>(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var folded = char.IsSurrogate(text[i]) ? text[i].ToString() : SearchTextFolding.Fold(text[i].ToString());
            foreach (var character in folded)
            {
                builder.Append(character);
                origin.Add(i);
            }
        }
        return (builder.ToString(), [.. origin]);
    }
}
