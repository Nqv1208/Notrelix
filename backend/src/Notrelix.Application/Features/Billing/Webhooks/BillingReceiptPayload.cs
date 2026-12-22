using System.Text.Json.Nodes;
using Notrelix.Domain.Billing.BillingEvents;

namespace Notrelix.Application.Features.Billing.Webhooks;

/// <summary>
/// The part of a delivery its receipt keeps. A card or customer event carries the holder's name, email and address and the
/// card's facts, none of which its handling needs (the cards are read again from the provider), so only the ids are stored.
/// Every other event is stored as received.
/// </summary>
public static class BillingReceiptPayload
{
    public static string For(BillingEventType? type, string rawBody)
    {
        if (type is not BillingEventType.PaymentMethodsChanged || JsonNode.Parse(rawBody) is not JsonObject root) return rawBody;

        var data = root["data"] as JsonObject;
        var subject = data?["object"] as JsonObject;
        var previous = data?["previous_attributes"] as JsonObject;
        var kept = new JsonObject
        {
            ["id"] = root["id"]?.DeepClone(),
            ["type"] = root["type"]?.DeepClone(),
            ["created"] = root["created"]?.DeepClone(),
            ["data"] = new JsonObject
            {
                ["object"] = new JsonObject
                {
                    ["id"] = Reference(subject?["id"]),
                    ["object"] = Reference(subject?["object"]),
                    ["customer"] = Reference(subject?["customer"]),
                },
                ["previous_attributes"] = new JsonObject { ["customer"] = Reference(previous?["customer"]) },
            },
        };
        return kept.ToJsonString();
    }

    // Only a plain id is kept: an expanded object would bring the personal data back.
    private static JsonNode? Reference(JsonNode? node) =>
        node?.GetValueKind() == System.Text.Json.JsonValueKind.String ? node.DeepClone() : null;
}
