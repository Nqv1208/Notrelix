using Notrelix.API.Extensions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Infrastructure.Auth;

namespace Notrelix.API.Endpoints.Identity.Auth;

/// <summary>
/// Reads whether a provider or company sign-in start comes from a native app: the <c>X-Notrelix-Client</c> header, or the
/// <c>client</c> query value when a browser opens the address. A native start must carry a PKCE S256 challenge and the one
/// return address the apps register; anything else is refused and no provider is ever contacted.
/// </summary>
internal static class NativeFlowRequest
{
    internal readonly record struct Start(NativeLoginContext? Native, bool Invalid);

    public static Start Resolve(HttpRequest request, string? client, string? codeChallenge, string? returnUri)
    {
        var kind = NativeClientRequest.Kind(request) ?? NativeAuthHandoff.KindOf(client);
        if (kind is null)
            return new Start(null, Invalid: !string.IsNullOrWhiteSpace(client));

        if (!NativeAuthHandoff.IsChallenge(codeChallenge)
            || !string.Equals(returnUri, NativeAuthHandoff.ReturnUri, StringComparison.Ordinal))
            return new Start(null, Invalid: true);

        return new Start(new NativeLoginContext(kind, codeChallenge!), Invalid: false);
    }

    public static IResult InvalidProblem() =>
        Result<string>.Failure(new ApplicationError(
            NativeAuthErrorCodes.InvalidRequest,
            "A native sign-in needs client=desktop|mobile, a PKCE S256 codeChallenge and the registered returnUri.",
            ApplicationErrorType.Validation)).ToApiResult();

    /// <summary>The session the callback issues belongs to the app that started the flow, not to the system browser.</summary>
    public static void MarkFlowKind(HttpContext http, NativeLoginContext native) =>
        http.Items[NativeClientRequest.FlowKindItem] = native.Kind;

    /// <summary>The sign-in finished (a session, or an MFA step the app completes): the system browser goes back to the app with the one-time code.</summary>
    public static async Task<IResult> HandoffAsync(INativeAuthCodeStore store, NativeLoginContext native, AuthResult auth)
    {
        var code = await store.IssueAsync(new NativeAuthCodeGrant(native.Kind, native.CodeChallenge, auth), CancellationToken.None);
        return Results.Redirect(NativeAuthHandoff.CodeRedirect(code));
    }
}
