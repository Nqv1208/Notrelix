using System.Text.Json;

namespace Notrelix.Application.Features.Billing.Operations;

/// <summary>
/// The one id a person searches the logs for: the billing operation id. It goes to the provider in the idempotency key of the
/// operation's calls (and in the metadata of a checkout), and comes back on the provider's events in one of the two.
/// </summary>
public static class BillingOperationTrace
{
    public const string KeyPrefix = "notrelix-billing-operation-";

    public const string MetadataKey = "notrelix_operation_id";

    /// <summary>The operation a provider event answers, when it says. Only the id is read, so only the id can reach a log.</summary>
    public static Guid? OperationIdOf(string providerEvent)
    {
        using var document = JsonDocument.Parse(providerEvent);
        var root = document.RootElement;
        if (Text(root, "request", "idempotency_key") is { } key && key.StartsWith(KeyPrefix, StringComparison.Ordinal)
            && key.Length >= KeyPrefix.Length + 36 && Guid.TryParseExact(key.AsSpan(KeyPrefix.Length, 36), "D", out var fromKey))
            return fromKey;

        return Guid.TryParse(Text(root, "data", "object", "metadata", MetadataKey), out var fromMetadata) ? fromMetadata : null;
    }

    private static string? Text(JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element)) return null;
        }

        return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
    }
}
