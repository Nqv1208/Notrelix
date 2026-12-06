using Microsoft.Extensions.Options;

namespace Notrelix.API.Options;

public sealed class SecurityHeaderOptionsValidator : IValidateOptions<SecurityHeaderOptions>
{
    public ValidateOptionsResult Validate(string? name, SecurityHeaderOptions options)
    {
        if (!options.EnableCsp)
            return ValidateOptionsResult.Success;

        if (string.IsNullOrWhiteSpace(options.ContentSecurityPolicy))
        {
            return ValidateOptionsResult.Fail(
                $"{SecurityHeaderOptions.SectionName}:ContentSecurityPolicy must not be empty while EnableCsp is true.");
        }

        // A line break would let the value split into a second response header.
        return options.ContentSecurityPolicy.AsSpan().IndexOfAny('\r', '\n') >= 0
            ? ValidateOptionsResult.Fail(
                $"{SecurityHeaderOptions.SectionName}:ContentSecurityPolicy must be a single line.")
            : ValidateOptionsResult.Success;
    }
}

public sealed class OAuthRedirectOptionsValidator : IValidateOptions<OAuthRedirectOptions>
{
    public ValidateOptionsResult Validate(string? name, OAuthRedirectOptions options)
    {
        foreach (var (key, value) in new[]
                 {
                     (nameof(OAuthRedirectOptions.FrontendSuccessUrl), options.FrontendSuccessUrl),
                     (nameof(OAuthRedirectOptions.FrontendFailureUrl), options.FrontendFailureUrl),
                     (nameof(OAuthRedirectOptions.FrontendMfaUrl), options.FrontendMfaUrl),
                 })
        {
            if (!IsRelativePathOrHttpUrl(value))
            {
                return ValidateOptionsResult.Fail(
                    $"OAuth:{key} must be a path starting with a single '/' or an absolute http(s) URL.");
            }
        }

        return ValidateOptionsResult.Success;
    }

    private static bool IsRelativePathOrHttpUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        if (value[0] == '/')
            return value.Length == 1 || (value[1] != '/' && value[1] != '\\');

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
    }
}
