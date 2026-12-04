using Notrelix.API.Extensions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Infrastructure.Auth;

namespace Notrelix.API.Endpoints.Identity.Auth;

/// <summary>
/// What the callbacks of a sign-in the person confirmed for their native app do: mark the session as the app's and hand the
/// system browser back to the app with a one-time code.
/// </summary>
internal static class NativeFlowRequest
{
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
