using System.Text.Json;
using System.Text.Json.Nodes;

namespace Notrelix.Application.Features.Documents.Pages.Services;

/// <summary>
/// What a public reader may see of a page's blocks: the text-like types only, with a text run keeping its formatting
/// marks but never a person or page mention. Images, files, videos, board embeds, page references and the table of
/// contents are left out, because each points at something a reader with no sign-in has no right to (an attachment,
/// a board, another page).
/// </summary>
public static class PublicPageContent
{
    private static readonly HashSet<BlockType> Shown =
    [
        BlockType.Text, BlockType.Heading1, BlockType.Heading2, BlockType.Heading3, BlockType.BulletList,
        BlockType.NumberedList, BlockType.ToDo, BlockType.Toggle, BlockType.Quote, BlockType.Divider,
        BlockType.Code, BlockType.Callout, BlockType.Table,
    ];

    private static readonly HashSet<string> Marks =
        ["bold", "italic", "underline", "strike", "code", "superscript", "subscript", "link", "color", "highlight"];

    public static bool IsShown(BlockType type) => Shown.Contains(type);

    /// <summary>Rich text v1 reduced to its version and runs, with mention marks removed.</summary>
    public static JsonElement Content(string? json)
    {
        var node = Parse(json) as JsonObject;
        var runs = node?["runs"] is JsonArray array ? array.DeepClone() : new JsonArray();
        var result = new JsonObject { ["v"] = 1, ["runs"] = runs };
        Strip(result);
        return JsonSerializer.SerializeToElement(result);
    }

    /// <summary>The block's own settings, with mention marks removed from any text inside (table cells).</summary>
    public static JsonElement Properties(string? json)
    {
        var node = Parse(json) ?? new JsonObject();
        Strip(node);
        return JsonSerializer.SerializeToElement(node);
    }

    private static JsonNode? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonNode.Parse(json); }
        catch (JsonException) { return null; }
    }

    private static void Strip(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj["marks"] is JsonArray marks)
                {
                    for (var i = marks.Count - 1; i >= 0; i--)
                    {
                        var type = (marks[i] as JsonObject)?["type"]?.GetValue<string>();
                        if (type is null || !Marks.Contains(type)) marks.RemoveAt(i);
                    }
                }
                foreach (var child in obj.Select(p => p.Value).ToList()) Strip(child);
                break;
            case JsonArray array:
                foreach (var child in array) Strip(child);
                break;
        }
    }
}
