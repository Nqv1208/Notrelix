namespace Notrelix.Application.Features.Integrations.Connections;

/// <summary>When an access token the provider issued at <c>now</c> stops being valid, from the lifetime it stated.</summary>
public static class IntegrationTokenExpiry
{
    /// <summary>Null when the provider stated no lifetime (or a lifetime that cannot be used): nothing is scheduled to renew.</summary>
    public static DateTimeOffset? At(DateTimeOffset issuedAt, int? expiresInSeconds)
        => expiresInSeconds is > 0 and var seconds ? issuedAt.AddSeconds(seconds) : null;
}
