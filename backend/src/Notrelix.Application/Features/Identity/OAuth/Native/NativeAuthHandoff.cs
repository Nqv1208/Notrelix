using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Notrelix.Application.Features.Identity.OAuth.Native;

/// <summary>Which native app started a provider or company sign-in, and the PKCE challenge only that app can answer.</summary>
/// <summary>
/// Which native app started a provider or company sign-in, the PKCE challenge only that app can answer, and the id of the flow it
/// started: every redirect back to the app carries <c>flow=</c>, so the app ignores a callback that is not its own.
/// </summary>
public sealed record NativeLoginContext(string Kind, string CodeChallenge, string FlowId);

/// <summary>
/// The contract with the native apps (desktop, mobile). The system browser finishes the provider sign-in and is sent
/// to <see cref="ReturnUri"/> with a one-time code; the app trades the code and its PKCE verifier for the session at
/// <c>POST /api/v1/auth/native/exchange</c>. No cookie is ever set for a native flow.
/// </summary>
public static partial class NativeAuthHandoff
{
    public const string ReturnUri = "notrelix://auth/callback";
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(60);

    /// <summary>How long the person has to confirm a native sign-in the app started.</summary>
    public static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(10);

    [GeneratedRegex("^[A-Za-z0-9_-]{43}$")]
    private static partial Regex ChallengeShape();

    [GeneratedRegex("^[A-Za-z0-9_-]{43,128}$")]
    private static partial Regex VerifierShape();

    /// <summary>The kind a header or query value names; null for anything else.</summary>
    public static string? KindOf(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        SessionClientKinds.Mobile => SessionClientKinds.Mobile,
        SessionClientKinds.Desktop => SessionClientKinds.Desktop,
        _ => null,
    };

    /// <summary>A PKCE S256 challenge: the unpadded base64url of a SHA-256 digest.</summary>
    public static bool IsChallenge(string? value) => value is not null && ChallengeShape().IsMatch(value);

    public static bool IsVerifier(string? value) => value is not null && VerifierShape().IsMatch(value);

    public static bool VerifierMatches(string verifier, string challenge)
    {
        var computed = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(challenge));
    }

    public static string ErrorRedirect(string errorCode, string flowId) =>
        $"{ReturnUri}?error={Uri.EscapeDataString(errorCode)}&flow={Uri.EscapeDataString(flowId)}";

    public static string CodeRedirect(string code, string flowId) =>
        $"{ReturnUri}?code={Uri.EscapeDataString(code)}&flow={Uri.EscapeDataString(flowId)}";
}

public static class NativeAuthErrorCodes
{
    /// <summary>The start asked for a native flow without a valid challenge, or with a return address that is not ours.</summary>
    public const string InvalidRequest = "identity.native.invalid-request";

    /// <summary>The code is unknown, expired or already used.</summary>
    public const string CodeInvalid = "identity.native.code-invalid";

    /// <summary>The verifier does not answer the challenge the flow started with.</summary>
    public const string VerifierInvalid = "identity.native.verifier-invalid";

    /// <summary>The code was issued to another kind of client.</summary>
    public const string ClientMismatch = "identity.native.client-mismatch";

    /// <summary>The person chose Huỷ on the confirmation page.</summary>
    public const string Cancelled = "identity.native.cancelled";
}
