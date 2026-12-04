using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Notrelix.API.Extensions;
using Notrelix.API.Middleware;
using Notrelix.API.Options;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Identity.OAuth;
using Notrelix.Application.Features.Identity.OAuth.Commands.StartNativeFlow;
using Notrelix.Application.Features.Identity.OAuth.Commands.StartOAuthLogin;
using Notrelix.Application.Features.Identity.OAuth.Native;
using Notrelix.Application.Features.Identity.Sso.Commands.StartSsoSignIn;
using Notrelix.Infrastructure.Auth;

namespace Notrelix.API.Endpoints.Identity.Auth.Commands;

/// <summary>The body of a native app's provider start; the provider is in the path.</summary>
public sealed record NativeStartRequest(string? CodeChallenge, string? ReturnUri);

/// <param name="AuthorizeUrl">The Notrelix confirmation page the system browser opens; never a provider address.</param>
/// <param name="FlowId">The opaque id of the flow; every redirect back to the app carries it as <c>flow=</c>.</param>
public sealed record NativeStartResponse(string AuthorizeUrl, string FlowId);

/// <summary>
/// A native app starts a provider or company sign-in only by asking with its header, and the person confirms it in the system browser before
/// anything is sent to a provider. A link that did not come from the person's own app start can show them a page and nothing more.
/// </summary>
public static class NativeFlowEndpoints
{
    internal const string SsoProvider = StartNativeFlowCommandHandler.Sso;
    private const string FlowCookie = "nativeFlow";
    private const string FlowPath = "/api/v1/auth/native/flow";

    public static IEndpointRouteBuilder MapNativeFlow(this IEndpointRouteBuilder group)
    {
        group.MapPublicPost("/oauth/{provider}/start", StartProviderAsync)
            .WithName("Identity.Auth.OAuth.NativeStart")
            .Produces<NativeStartResponse>(StatusCodes.Status200OK, "application/json")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status429TooManyRequests)
            .WithTags("Identity.Auth")
            .WithSummary("Start a provider sign-in for a native app")
            .WithDescription("Only a native app starts a native sign-in: POST with X-Notrelix-Client: desktop or mobile and { codeChallenge (PKCE S256, base64url), returnUri: notrelix://auth/callback }; the provider (github, google, microsoft) is in the path. The company sign-in is POST /api/v1/auth/sso/start with the same header and fields plus email. The answer is { authorizeUrl, flowId }: a Notrelix page in the system browser carrying an opaque flow id, never a provider address. The page asks the person to confirm, then sets a browser binding and sends the browser to the provider; the callback redirects to notrelix://auth/callback?code=<one-time code>&flow=<flowId> (or ?error=<errorCode>&flow=<flowId>) and the app finishes at POST /api/v1/auth/native/exchange. Errors: identity.native.invalid-request (400: no native header, another returnUri, a bad challenge, an unknown provider), identity.native.cancelled (the person chose Huỷ), then identity.oauth.* and identity.sso.* codes. The browser sign-in is GET on this path.")
            .WithMetadata(new RateLimitPolicyAttribute("AuthCredentialByIp"));

        // Pages of the system browser, not API operations: they answer HTML and redirects.
        group.MapPublicGet("/native/flow/{flowId}", ShowAsync).ExcludeFromDescription()
            .WithMetadata(new RateLimitPolicyAttribute("AuthCredentialByIp"));
        group.MapPublicPost("/native/flow/{flowId}/continue", ContinueAsync).ExcludeFromDescription()
            .WithMetadata(new NativeFlowConfirmationAttribute(), new RateLimitPolicyAttribute("AuthCredentialByIp"));
        group.MapPublicPost("/native/flow/{flowId}/cancel", CancelAsync).ExcludeFromDescription()
            .WithMetadata(new NativeFlowConfirmationAttribute(), new RateLimitPolicyAttribute("AuthCredentialByIp"));
        return group;
    }

    private static Task<IResult> StartProviderAsync(
        string provider, NativeStartRequest request, HttpContext http, ISender sender, IOptions<SsoRedirectOptions> options) =>
        StartAsync(provider, null, request.CodeChallenge, request.ReturnUri, http, sender, options);

    /// <summary>The start of a native sign-in, from the provider path or the company start: only the app, by header, and nothing is sent to a provider.</summary>
    internal static async Task<IResult> StartAsync(
        string provider, string? email, string? codeChallenge, string? returnUri,
        HttpContext http, ISender sender, IOptions<SsoRedirectOptions> options)
    {
        var result = await sender.Send(new StartNativeFlowCommand
        {
            ClientKind = NativeClientRequest.Kind(http.Request),
            Provider = provider,
            Email = email,
            CodeChallenge = codeChallenge,
            ReturnUri = returnUri,
        });
        if (!result.Succeeded || result.Data is null)
            return result.ToApiResult();

        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new NativeStartResponse($"{options.Value.ApiBaseUrl(http.Request)}{FlowPath}/{result.Data}", result.Data));
    }

    private static async Task<IResult> ShowAsync(string flowId, HttpContext http, INativeFlowStore store)
    {
        Harden(http);
        // Two secrets only this browser will hold: one in the form, one in a cookie the form post must bring back.
        var confirm = NewSecret();
        var binding = NewSecret();
        var flow = await store.ShowAsync(flowId, StateBinding.Hash(confirm), StateBinding.Hash(binding), CancellationToken.None);
        if (flow is null)
            return Page(StatusCodes.Status400BadRequest, ExpiredBody);

        http.Response.Cookies.Append(FlowCookie, binding, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = http.Request.IsHttps,
            Path = FlowPath,
            MaxAge = NativeAuthHandoff.FlowLifetime,
        });

        var device = flow.Kind == "mobile" ? "điện thoại" : "máy tính";
        var action = $"{FlowPath}/{WebUtility.HtmlEncode(flowId)}";
        return Page(StatusCodes.Status200OK, $"""
            <h1>Đăng nhập vào ứng dụng Notrelix trên {device} này?</h1>
            <p>Sign in to the Notrelix app on this {(flow.Kind == "mobile" ? "phone" : "computer")}? Only continue if you just asked for this in the app.</p>
            <form method="post" action="{action}/continue"><input type="hidden" name="confirm" value="{confirm}"><button type="submit">Tiếp tục</button></form>
            <form method="post" action="{action}/cancel"><input type="hidden" name="confirm" value="{confirm}"><button type="submit" class="secondary">Huỷ</button></form>
            """);
    }

    private static async Task<IResult> CancelAsync(string flowId, HttpContext http, INativeFlowStore store)
    {
        Harden(http);
        var flow = await ConfirmedAsync(flowId, http, store);
        return flow is null
            ? Page(StatusCodes.Status400BadRequest, ExpiredBody)
            : Results.Redirect(NativeAuthHandoff.ErrorRedirect(NativeAuthErrorCodes.Cancelled, flowId));
    }

    private static async Task<IResult> ContinueAsync(
        string flowId,
        HttpContext http,
        INativeFlowStore store,
        ISender sender,
        ICookieService cookies,
        IOptions<SsoRedirectOptions> redirectOptions)
    {
        Harden(http);
        var flow = await ConfirmedAsync(flowId, http, store);
        if (flow is null)
            return Page(StatusCodes.Status400BadRequest, ExpiredBody);

        // From here this is the ordinary provider sign-in: the same binding cookie ties its callback to this browser.
        var native = new NativeLoginContext(flow.Kind, flow.CodeChallenge, flowId);
        var binding = http.Request.Cookies[FlowCookie]!;

        if (flow.Provider == StartNativeFlowCommandHandler.Sso)
        {
            var sso = await sender.Send(new StartSsoSignInCommand
            {
                Email = flow.Email!,
                RedirectUri = redirectOptions.Value.CallbackUrl(http.Request),
                BrowserBinding = binding,
                Native = native,
            });
            if (!sso.Succeeded || sso.Data is null)
                return Results.Redirect(NativeAuthHandoff.ErrorRedirect(Notrelix.Application.Features.Identity.Sso.SsoErrorCodes.Normalize(sso.TypedErrors.FirstOrDefault()?.Code), flowId));

            cookies.SetSsoBindingCookie(binding);
            return Results.Redirect(sso.Data.AuthorizationUrl);
        }

        var unavailable = Results.Redirect(NativeAuthHandoff.ErrorRedirect(OAuthLoginErrorCodes.ProviderUnavailable, flowId));
        if (!Enum.TryParse<Domain.Identity.OAuth.OAuthProvider>(flow.Provider, ignoreCase: true, out var provider))
            return unavailable;

        var started = await sender.Send(new StartOAuthLoginCommand { Provider = provider, BrowserBinding = binding, Native = native });
        if (!started.Succeeded || started.Data is null)
            return unavailable;

        cookies.SetOAuthBindingCookie(binding);
        return Results.Redirect(started.Data.AuthorizationUrl);
    }

    /// <summary>
    /// The flow, only when the form's secret and the cookie both belong to the browser that was shown the page. The flow is used up
    /// either way, and the cookie goes with it.
    /// </summary>
    private static async Task<NativeFlow?> ConfirmedAsync(string flowId, HttpContext http, INativeFlowStore store)
    {
        var cookie = http.Request.Cookies[FlowCookie];
        http.Response.Cookies.Delete(FlowCookie, new CookieOptions { Path = FlowPath });

        var form = http.Request.HasFormContentType ? await http.Request.ReadFormAsync() : null;
        var flow = await store.ConsumeAsync(flowId, CancellationToken.None);
        if (flow is not { Rendered: true } || form is null)
            return null;

        return StateBinding.Matches(form["confirm"].ToString(), flow.ConfirmHash) && StateBinding.Matches(cookie, flow.BindingHash)
            ? flow
            : null;
    }

    /// <summary>The page is never framed (clickjacking), cached or leaked through a referrer.</summary>
    private static void Harden(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'";
        http.Response.Headers["X-Frame-Options"] = "DENY";
        http.Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    private static string NewSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private const string ExpiredBody =
        "<h1>Liên kết đăng nhập không còn hiệu lực</h1><p>This sign-in link is no longer valid. Go back to the Notrelix app and start again.</p>";

    private static IResult Page(int status, string body) => Results.Content(
        $$"""
        <!doctype html><html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <meta name="referrer" content="no-referrer"><title>Notrelix</title>
        <style>body{font:16px system-ui,sans-serif;max-width:28rem;margin:12vh auto;padding:0 1rem;color:#161a21}
        h1{font-size:1.25rem;line-height:1.4}form{display:inline-block;margin:.5rem .5rem 0 0}
        button{font:inherit;padding:.6rem 1.2rem;border-radius:8px;border:1px solid #161a21;background:#161a21;color:#fff;cursor:pointer}
        button.secondary{background:#fff;color:#161a21}</style></head><body>{{body}}</body></html>
        """,
        "text/html; charset=utf-8",
        statusCode: status);
}
