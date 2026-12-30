using System.Text.Json;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Public.Secrets;

namespace Notrelix.Application.Features.Integrations.Connections;

/// <summary>
/// Reads the access token of a connection through its secret reference (the version the connection points at). The token is
/// returned to the caller that makes the provider call and nowhere else: it is never logged, returned or put in an event.
/// </summary>
public static class IntegrationAccessTokens
{
    public static async Task<string?> ReadAsync(
        IIntegrationDbContext context, IIntegrationSecretStore secrets, IntegrationConnection connection, CancellationToken cancellationToken)
    {
        var reference = await context.IntegrationSecretVersions
            .AsNoTracking()
            .Where(v => v.ConnectionId == connection.Id && v.Version == connection.CurrentSecretVersion)
            .Select(v => v.SecretReference)
            .FirstOrDefaultAsync(cancellationToken);
        if (reference is null) return null;

        var tokenSet = await secrets.ReadAsync(reference.Value, cancellationToken);
        if (string.IsNullOrEmpty(tokenSet)) return null;

        try
        {
            using var document = JsonDocument.Parse(tokenSet);
            return document.RootElement.TryGetProperty("accessToken", out var token) && token.ValueKind == JsonValueKind.String
                ? token.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
