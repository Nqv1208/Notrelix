using System.Text.Json;
using Notrelix.Application.Features.Billing.Webhooks;

namespace Notrelix.Infrastructure.Billing.Stripe;

/// <summary>
/// Verifies a Stripe delivery the way Stripe documents: the <c>Stripe-Signature</c> header carries <c>t=</c> (the signing time)
/// and one or more <c>v1=</c> HMAC-SHA256 values over <c>"{t}.{rawBody}"</c>, keyed with the endpoint's signing secret. Any
/// matching <c>v1</c> is accepted, compared in constant time; a timestamp more than five minutes from now is rejected. Other
/// header entries are ignored. The envelope is read only after the signature holds.
/// </summary>
internal sealed class StripeWebhookVerifier(IOptionsMonitor<StripeBillingOptions> options, IDateTimeProvider clock) : IBillingWebhookVerifier
{
    public const string SignatureHeader = "Stripe-Signature";
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    private const int MaxHeaderLength = 4096;
    private const int MaxEventIdLength = 256;
    private const int MaxEventTypeLength = 100;
    private const int MaxObjectIdLength = 255;
    private const long MaxUnixSeconds = 253402300799;

    public BillingWebhookVerification Verify(string rawBody, string? signatureHeader)
    {
        var secret = options.CurrentValue.WebhookSecret;
        if (string.IsNullOrWhiteSpace(secret)) return new(BillingWebhookStatus.NotConfigured, null);

        if (string.IsNullOrEmpty(rawBody)
            || string.IsNullOrWhiteSpace(signatureHeader)
            || signatureHeader.Length > MaxHeaderLength
            || !TryParseHeader(signatureHeader, out var timestamp, out var signatures))
        {
            return Rejected();
        }

        var expected = Encoding.ASCII.GetBytes(Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{rawBody}"))));
        var matched = false;
        foreach (var signature in signatures)
        {
            var candidate = Encoding.ASCII.GetBytes(signature);
            matched |= candidate.Length == expected.Length && CryptographicOperations.FixedTimeEquals(candidate, expected);
        }

        if (!matched) return Rejected();

        var age = clock.UtcNow - DateTimeOffset.FromUnixTimeSeconds(timestamp);
        if (age.Duration() > Tolerance) return Rejected();

        return TryReadEnvelope(rawBody, out var verified)
            ? new(BillingWebhookStatus.Verified, verified)
            : Rejected();
    }

    private static BillingWebhookVerification Rejected() => new(BillingWebhookStatus.Rejected, null);

    private static bool TryParseHeader(string header, out long timestamp, out List<string> signatures)
    {
        timestamp = 0;
        signatures = [];
        var hasTimestamp = false;
        foreach (var part in header.Split(','))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0) continue;

            var key = part[..separator].Trim();
            var value = part[(separator + 1)..].Trim();
            if (key == "t" && long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                && parsed is >= 0 and <= MaxUnixSeconds)
            {
                timestamp = parsed;
                hasTimestamp = true;
            }
            else if (key == "v1" && value.Length > 0)
            {
                signatures.Add(value);
            }
        }

        return hasTimestamp && signatures.Count > 0;
    }

    private static bool TryReadEnvelope(string rawBody, out VerifiedBillingEvent verified)
    {
        verified = null!;
        try
        {
            using var document = JsonDocument.Parse(rawBody);
            var root = document.RootElement;
            if (!root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("created", out var created) || created.ValueKind != JsonValueKind.Number
                || !created.TryGetInt64(out var createdSeconds) || createdSeconds < 0 || createdSeconds > MaxUnixSeconds)
            {
                return false;
            }

            var eventId = id.GetString();
            var eventType = type.GetString();
            if (string.IsNullOrWhiteSpace(eventId) || eventId.Length > MaxEventIdLength
                || string.IsNullOrWhiteSpace(eventType) || eventType.Length > MaxEventTypeLength)
            {
                return false;
            }

            string? objectId = null;
            if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("object", out var obj) && obj.ValueKind == JsonValueKind.Object
                && obj.TryGetProperty("id", out var objId) && objId.ValueKind == JsonValueKind.String)
            {
                var value = objId.GetString();
                objectId = string.IsNullOrWhiteSpace(value) || value.Length > MaxObjectIdLength ? null : value;
            }

            verified = new VerifiedBillingEvent(
                eventId, eventType, DateTimeOffset.FromUnixTimeSeconds(createdSeconds), objectId, rawBody);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
