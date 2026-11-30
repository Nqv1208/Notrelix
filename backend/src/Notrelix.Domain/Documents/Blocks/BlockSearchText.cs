using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Notrelix.Domain.Documents.Blocks;

/// <summary>
/// The plain words of a block, which body search matches (UC-DCT-G07): every <c>text</c> of its content in
/// reading order, the runs of one group (a paragraph, a table cell, a caption) joined as written and groups
/// parted by a space. Task tokens (<c>[[task:id]]</c>) are left out because they are ids, not words.
/// </summary>
public static partial class BlockSearchText
{
    public static string Of(BlockContent content)
    {
        using var document = JsonDocument.Parse(content.Data.Value);
        var builder = new StringBuilder();
        Collect(document.RootElement, builder);
        var text = TaskToken().Replace(builder.ToString(), " ");
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static void Collect(JsonElement element, StringBuilder builder)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (property.NameEquals("text") && property.Value.ValueKind == JsonValueKind.String)
                        builder.Append(property.Value.GetString());
                    else
                        Collect(property.Value, builder);
                }
                break;
            case JsonValueKind.Array:
                var before = builder.Length;
                foreach (var item in element.EnumerateArray())
                    Collect(item, builder);
                if (builder.Length > before) builder.Append(' ');
                break;
        }
    }

    [GeneratedRegex(@"\[\[task:[^\]\s]+\]\]")]
    private static partial Regex TaskToken();
}
