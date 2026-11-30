namespace Notrelix.Infrastructure.Configuration;

public sealed class FrontendOptions
{
    public const string SectionName = "Frontend";

    public required Uri AppBaseUrl { get; init; }
}

public static class FrontendOptionsExtensions
{
    /// <summary>
    /// The app address without a trailing slash, or null when the host has no valid Frontend:AppBaseUrl (a host that does not run
    /// the startup validation). An email must still go out then, just without app links.
    /// </summary>
    public static string? AppBaseUrlOrNull(this IOptions<FrontendOptions> options)
    {
        try
        {
            var url = options.Value.AppBaseUrl;
            return url is { IsAbsoluteUri: true } && url.Scheme is "http" or "https" ? url.ToString().TrimEnd('/') : null;
        }
        catch (OptionsValidationException)
        {
            return null;
        }
    }
}
