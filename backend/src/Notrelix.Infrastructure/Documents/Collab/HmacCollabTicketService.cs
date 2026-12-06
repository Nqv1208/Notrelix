using System.Buffers.Text;
using System.Text.Json;
using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.Infrastructure.Documents.Collab;

/// <summary>
/// Signs and verifies collab tickets: <c>base64url(payload).base64url(HMAC-SHA256(key, purpose + payload))</c>.
/// The ticket is bound to one page, one person and one tenant and lives 60 seconds; the collab server never
/// verifies it itself, it hands it to the authorize endpoint, so only this API needs the key.
/// </summary>
public sealed class HmacCollabTicketService : ICollabTicketService
{
    private const string Purpose = "notrelix.collab.ticket.v1:";
    private const int MaxTokenLength = 2048;

    private readonly byte[] _key;
    private readonly TimeProvider _clock;

    public HmacCollabTicketService(IOptions<CollabOptions> options, TimeProvider clock)
    {
        _key = Encoding.UTF8.GetBytes(options.Value.TicketKey);
        _clock = clock;
    }

    public string Issue(CollabTicket ticket)
    {
        if (_key.Length < CollabOptions.MinimumSecretLength)
            throw new InvalidOperationException("Collab:TicketKey is not configured.");

        var payload = JsonSerializer.SerializeToUtf8Bytes(new Wire(
            ticket.Jti, ticket.PageId, ticket.UserId, ticket.AccountId, ticket.WorkspaceId, ticket.Mode,
            ticket.Epoch, ticket.SchemaVersion, ticket.DisplayName, ticket.ExpiresAt.ToUnixTimeSeconds()));
        return Base64Url.EncodeToString(payload) + "." + Base64Url.EncodeToString(Sign(payload));
    }

    public CollabTicket? Verify(string token)
    {
        if (_key.Length < CollabOptions.MinimumSecretLength || string.IsNullOrEmpty(token) || token.Length > MaxTokenLength)
            return null;
        var dot = token.IndexOf('.');
        if (dot <= 0 || dot == token.Length - 1) return null;

        try
        {
            var payload = Base64Url.DecodeFromChars(token.AsSpan(0, dot));
            var signature = Base64Url.DecodeFromChars(token.AsSpan(dot + 1));
            if (!CryptographicOperations.FixedTimeEquals(Sign(payload), signature)) return null;

            var wire = JsonSerializer.Deserialize<Wire>(payload);
            if (wire is null || string.IsNullOrEmpty(wire.Jti) || wire.PageId == Guid.Empty || wire.UserId == Guid.Empty
                || wire.AccountId == Guid.Empty || wire.WorkspaceId == Guid.Empty)
                return null;

            var expires = DateTimeOffset.FromUnixTimeSeconds(wire.Exp);
            if (expires <= _clock.GetUtcNow()) return null;
            return new CollabTicket(
                wire.Jti, wire.PageId, wire.UserId, wire.AccountId, wire.WorkspaceId, wire.Mode, wire.Epoch,
                wire.SchemaVersion, wire.Name ?? string.Empty, expires);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private byte[] Sign(byte[] payload)
    {
        using var hmac = new HMACSHA256(_key);
        hmac.TransformBlock(Encoding.UTF8.GetBytes(Purpose), 0, Purpose.Length, null, 0);
        hmac.TransformFinalBlock(payload, 0, payload.Length);
        return hmac.Hash!;
    }

    private sealed record Wire(
        string Jti, Guid PageId, Guid UserId, Guid AccountId, Guid WorkspaceId, string Mode,
        int Epoch, int SchemaVersion, string? Name, long Exp);
}
