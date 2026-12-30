using System.Text.Json;
using System.Text.RegularExpressions;

namespace Notrelix.Application.Features.Accounts.Scim;

/// <summary>A status and the SCIM document to answer with (null: no body).</summary>
public sealed record ScimResponse(int Status, object? Body = null);

public sealed class ScimError(int status, string detail, string? scimType = null) : Exception(detail)
{
    public const string Schema = "urn:ietf:params:scim:api:messages:2.0:Error";

    public int Status { get; } = status;
    public string? ScimType { get; } = scimType;

    public ScimResponse ToResponse() => new(Status, Body(Status, Message, ScimType));

    public static Dictionary<string, object> Body(int status, string detail, string? scimType = null)
    {
        var body = new Dictionary<string, object>
        {
            ["schemas"] = new[] { Schema },
            ["status"] = status.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["detail"] = detail,
        };
        if (scimType is not null) body["scimType"] = scimType;
        return body;
    }
}

/// <summary>What a directory says about one person; a null member was not sent.</summary>
public sealed record ScimUserInput
{
    public const string UserSchema = "urn:ietf:params:scim:schemas:core:2.0:User";

    public string? UserName { get; init; }
    public string? ExternalId { get; init; }
    public string? DisplayName { get; init; }
    public string? GivenName { get; init; }
    public string? FamilyName { get; init; }
    public bool? Active { get; init; }

    public static ScimUserInput FromResource(JsonElement resource)
    {
        if (resource.ValueKind != JsonValueKind.Object)
            throw new ScimError(400, "The body is not a SCIM resource.", "invalidSyntax");
        var input = new ScimUserInput();
        foreach (var property in resource.EnumerateObject())
            input = input.With(property.Name, property.Value);
        return input;
    }

    /// <summary>The PATCH operations of RFC 7644 §3.5.2 on the attributes this service keeps; others are ignored.</summary>
    public static ScimUserInput FromPatch(JsonElement patch)
    {
        if (patch.ValueKind != JsonValueKind.Object || !TryGet(patch, "Operations", out var operations)
            || operations.ValueKind != JsonValueKind.Array)
            throw new ScimError(400, "A patch needs its Operations.", "invalidSyntax");

        var input = new ScimUserInput();
        foreach (var operation in operations.EnumerateArray())
        {
            var op = operation.ValueKind == JsonValueKind.Object && TryGet(operation, "op", out var o) ? o.GetString()?.ToLowerInvariant() : null;
            if (op is not ("add" or "replace" or "remove"))
                throw new ScimError(400, "A patch operation is add, replace or remove.", "invalidSyntax");
            var path = TryGet(operation, "path", out var p) ? p.GetString() : null;
            var hasValue = TryGet(operation, "value", out var value);
            if (op == "remove")
            {
                if (string.Equals(path, "externalId", StringComparison.OrdinalIgnoreCase)) input = input with { ExternalId = string.Empty };
                continue;
            }
            if (!hasValue) throw new ScimError(400, "The operation has no value.", "invalidValue");
            if (path is not null) input = input.With(path, value);
            else if (value.ValueKind == JsonValueKind.Object)
                foreach (var property in value.EnumerateObject())
                    input = input.With(property.Name, property.Value);
            else throw new ScimError(400, "A patch without a path needs an object value.", "invalidValue");
        }
        return input;
    }

    private ScimUserInput With(string attribute, JsonElement value) => attribute.ToLowerInvariant() switch
    {
        "username" => this with { UserName = Text(value) },
        "externalid" => this with { ExternalId = Text(value) },
        "displayname" => this with { DisplayName = Text(value) },
        "active" => this with { Active = Flag(value) },
        "name.givenname" => this with { GivenName = Text(value) },
        "name.familyname" => this with { FamilyName = Text(value) },
        "name" when value.ValueKind == JsonValueKind.Object => value.EnumerateObject()
            .Aggregate(this, (current, part) => current.With("name." + part.Name, part.Value)),
        _ => this,
    };

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            value = property.Value;
            return true;
        }
        value = default;
        return false;
    }

    private static string? Text(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind != JsonValueKind.String) throw new ScimError(400, "A text attribute was expected.", "invalidValue");
        var text = value.GetString()!.Trim();
        if (text.Length > 256) throw new ScimError(400, "A value is longer than 256 characters.", "invalidValue");
        return text;
    }

    // Some directories send "False" as text.
    private static bool Flag(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String when bool.TryParse(value.GetString(), out var flag) => flag,
        _ => throw new ScimError(400, "active is true or false.", "invalidValue"),
    };
}

public static partial class ScimFilter
{
    [GeneratedRegex("""^\s*(userName|externalId)\s+eq\s+"([^"]{1,320})"\s*$""", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    /// <summary>The only filters offered: userName eq "x" and externalId eq "x". Null for no filter.</summary>
    public static (bool ByUserName, string Value)? Parse(string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return null;
        var match = Pattern().Match(filter);
        if (!match.Success)
            throw new ScimError(400, "Only userName eq and externalId eq are supported.", "invalidFilter");
        return (match.Groups[1].Value.Equals("userName", StringComparison.OrdinalIgnoreCase), match.Groups[2].Value);
    }
}
