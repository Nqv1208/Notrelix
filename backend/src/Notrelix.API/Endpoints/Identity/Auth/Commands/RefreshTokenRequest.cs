namespace Notrelix.API.Endpoints.Identity.Auth.Commands;

/// <summary>Body of the refresh and logout operations for a native client; a browser sends no body (its token is a cookie).</summary>
public sealed record RefreshTokenRequest
{
    /// <summary>The refresh token the native client holds. Read only when <c>X-Notrelix-Client: mobile or desktop</c> is sent.</summary>
    public string? RefreshToken { get; init; }
}
