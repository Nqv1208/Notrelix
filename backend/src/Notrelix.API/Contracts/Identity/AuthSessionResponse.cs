using System.Text.Json.Serialization;

namespace Notrelix.API.Contracts.Identity;

/// <summary>
/// Browser-facing result of a credential step (register, login, MFA completion,
/// refresh). For a browser, session tokens are delivered only as httpOnly cookies and are
/// deliberately not part of this body (D10): a script can never read them. A native client that
/// sends <c>X-Notrelix-Client: mobile or desktop</c> gets no cookies instead and reads the four token fields
/// below, which are omitted from every browser answer.
/// When <see cref="MfaRequired"/> is true no session exists yet and the client
/// must submit <see cref="MfaChallengeToken"/> with the code to the MFA verify
/// operation.
/// </summary>
public sealed record AuthSessionResponse
{
    /// <summary>UTC expiry of the access token carried by the cookie. Null while an MFA challenge is pending.</summary>
    public DateTime? ExpiresAt { get; init; }

    /// <summary>Mobile only: bearer access token.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AccessToken { get; init; }

    /// <summary>Mobile only: UTC expiry of <see cref="AccessToken"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? AccessTokenExpiresAt { get; init; }

    /// <summary>Mobile only: rotating refresh token, sent back in the body of the refresh operation.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RefreshToken { get; init; }

    /// <summary>Mobile only: UTC end of the session's idle window; each rotation moves it forward.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? RefreshTokenExpiresAt { get; init; }

    public UserDto? User { get; init; }

    public string WorkspaceProvisioning { get; init; } = "pending";

    public bool MfaRequired { get; init; }

    /// <summary>Single-use challenge token for the MFA verify operation.</summary>
    public string? MfaChallengeToken { get; init; }

    /// <summary>Factor to satisfy, for example "AuthenticatorApp".</summary>
    public string? MfaMethod { get; init; }

    public DateTime? MfaExpiresAt { get; init; }

    /// <summary>
    /// True when the person's Account requires MFA and they have no factor: no session exists yet and the
    /// client must run the required-enrollment operations with <see cref="MfaEnrollmentToken"/>.
    /// </summary>
    public bool MfaEnrollmentRequired { get; init; }

    /// <summary>Single-use token accepted only by the required-enrollment operations.</summary>
    public string? MfaEnrollmentToken { get; init; }

    /// <summary>One-time recovery codes, present only on the answer that finished required enrollment.</summary>
    public IReadOnlyList<string>? RecoveryCodes { get; init; }

    public static AuthSessionResponse From(AuthResult result, bool includeTokens = false) => new()
    {
        ExpiresAt = result.ExpiresAt,
        AccessToken = includeTokens ? result.AccessToken : null,
        AccessTokenExpiresAt = includeTokens && result.AccessToken is not null ? result.ExpiresAt : null,
        RefreshToken = includeTokens ? result.RefreshToken : null,
        RefreshTokenExpiresAt = includeTokens && result.RefreshToken is not null ? result.RefreshTokenExpiresAt : null,
        User = result.User,
        WorkspaceProvisioning = result.WorkspaceProvisioning,
        MfaRequired = result.MfaRequired,
        MfaChallengeToken = result.MfaChallengeToken,
        MfaMethod = result.MfaMethod,
        MfaExpiresAt = result.MfaExpiresAt,
        MfaEnrollmentRequired = result.MfaEnrollmentRequired,
        MfaEnrollmentToken = result.MfaEnrollmentToken,
        RecoveryCodes = result.RecoveryCodes
    };
}
