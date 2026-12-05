using Microsoft.Extensions.Options;
using Notrelix.API.ErrorHandling;
using Notrelix.Infrastructure.Auth.Csrf;

namespace Notrelix.API.Middleware;

/// <summary>
/// Browser CSRF protection per ADR-005.
/// Validates the Double Submit pair (csrf_token cookie + X-CSRF-Token header)
/// on unsafe requests that rely on ambient browser credentials. Token issuance
/// happens only through the bootstrap endpoint, never implicitly here.
/// Enforcement is fail-safe: Security:Csrf:Enabled defaults to true and may be
/// turned off only in Development/Testing (enforced at startup by
/// <see cref="CsrfOptionsValidator"/>).
/// </summary>
public sealed class CsrfValidationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly CsrfProtector _protector;
    private readonly ICsrfApplicabilityClassifier _classifier;
    private readonly CsrfOptions _options;

    public CsrfValidationMiddleware(
        RequestDelegate next,
        CsrfProtector protector,
        ICsrfApplicabilityClassifier classifier,
        IOptions<CsrfOptions> options)
    {
        _next = next;
        _protector = protector;
        _classifier = classifier;
        _options = options.Value;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!_options.Enabled)
        {
            await _next(context);
            return;
        }

        // Route-declared signature-authenticated provider callbacks carry no
        // ambient browser session (authenticity comes from the HMAC signature
        // and the inbound call is anonymous by contract), so the double-submit
        // threat model of ADR-005 does not apply to them. The exemption is
        // declared per endpoint metadata — never a blanket skip.
        if (context.GetEndpoint()?.Metadata.GetMetadata<SignatureAuthenticatedWebhookAttribute>() is not null)
        {
            await _next(context);
            return;
        }

        // The confirmation page of a native sign-in is answered by a form whose authenticity is a per-view secret in the
        // form plus a SameSite cookie bound to the browser that showed the page; no ambient session is read or set.
        if (context.GetEndpoint()?.Metadata.GetMetadata<NativeFlowConfirmationAttribute>() is not null)
        {
            await _next(context);
            return;
        }

        // The operator console authenticates with a bearer token from the Authorization header only: it has no
        // cookie to ride on. Its sign-in carries no credential yet and sets no cookie, so there is no ambient
        // session for a cross-site request to use (the session inventory records it as CSRF_NOT_REQUIRED).
        if (context.GetEndpoint()?.Metadata.GetMetadata<Notrelix.API.Security.OperatorEndpointAttribute>() is not null)
        {
            await _next(context);
            return;
        }

        if (_classifier.IsBrowserCsrfApplicable(context.Request)
            && !_protector.Validate(context))
        {
            await ProblemDetailsWriter.WriteCsrfForbiddenAsync(context, context.RequestAborted);
            return;
        }

        await _next(context);
    }
}

/// <summary>
/// Endpoint metadata marker for provider webhook routes authenticated by
/// request signature rather than by ambient browser credentials.
/// </summary>
[System.AttributeUsage(System.AttributeTargets.Method)]
public sealed class SignatureAuthenticatedWebhookAttribute : Attribute
{
}

/// <summary>Endpoint metadata marker for the confirm and cancel forms of a native sign-in (see <see cref="CsrfValidationMiddleware"/>).</summary>
[System.AttributeUsage(System.AttributeTargets.Method)]
public sealed class NativeFlowConfirmationAttribute : Attribute
{
}

public sealed class CsrfOptions
{
    /// <summary>
    /// Fail-safe default: enforcement is ON unless configuration explicitly
    /// disables it, and explicit disablement is rejected outside
    /// Development/Testing by <see cref="CsrfOptionsValidator"/>.
    /// </summary>
    public bool Enabled { get; init; } = true;
}
