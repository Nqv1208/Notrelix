using Notrelix.API.Endpoints.Identity.Auth.Commands;
using Notrelix.Application.Features.Identity.OAuth;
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
        return Results.Redirect(NativeAuthHandoff.CodeRedirect(code, native.FlowId));
    }

    /// <summary>
    /// The flow, only when the form's secret and the cookie both belong to the browser that was shown the page. The flow is used up
    /// either way, and the cookie goes with it.
    /// </summary>
    public static async ValueTask<NativeFlow?> ConfirmedAsync(string flowId, HttpContext http, INativeFlowStore store)
    {
        var cookie = http.Request.Cookies[NativeFlowEndpoints.FlowCookie];
        http.Response.Cookies.Delete(NativeFlowEndpoints.FlowCookie, new CookieOptions { Path = NativeFlowEndpoints.FlowPath });

        var form = http.Request.HasFormContentType ? await http.Request.ReadFormAsync() : null;
        var flow = await store.ConsumeAsync(flowId, CancellationToken.None);
        if (flow is not { Rendered: true } || form is null)
            return null;

        return StateBinding.Matches(form["confirm"].ToString(), flow.ConfirmHash) && StateBinding.Matches(cookie, flow.BindingHash)
            ? flow
            : null;
    }
}
