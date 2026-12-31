namespace Notrelix.Domain.Integrations.Connections;

/// <summary>
/// The typed, versioned configuration of a connection (UC-INT-D02). Each provider has one discriminator and a closed set of
/// schema versions; the configuration is a few typed columns (the address of a webhook, the granted scopes), never schema-less
/// JSON, and a secret is only ever a reference. A stored discriminator or version this build does not know is not used: the
/// consumer that would act on the connection skips it, so a row written by a newer build cannot be misread by an older one.
/// </summary>
public static class IntegrationConfigurationSchema
{
    public const string Webhook = "webhook";
    public const string GoogleCalendar = "google-calendar";
    public const string Slack = "slack";
    public const string GitHub = "github";

    /// <summary>The schema versions each discriminator may carry. Add a version here when its shape changes; never edit one in place.</summary>
    private static readonly IReadOnlyDictionary<string, int[]> Versions = new Dictionary<string, int[]>
    {
        [Webhook] = [1],
        [GoogleCalendar] = [1],
        [Slack] = [1],
        [GitHub] = [1],
    };

    public static int Current(string kind) => Versions[kind][^1];

    /// <summary>The discriminator a new connection of the provider is written with; null when the provider has no configuration schema yet.</summary>
    public static string? KindOf(IntegrationProvider provider) => provider switch
    {
        IntegrationProvider.Webhook => Webhook,
        IntegrationProvider.Google => GoogleCalendar,
        IntegrationProvider.Slack => Slack,
        IntegrationProvider.Github => GitHub,
        _ => null,
    };

    /// <summary>
    /// True when the discriminator is the provider's own, the version is one this build knows, and the typed fields satisfy that version:
    /// a webhook has an address, an OAuth provider has none.
    /// </summary>
    public static bool IsUsable(IntegrationProvider provider, string? kind, int version, string? targetUrl)
    {
        if (kind is null || KindOf(provider) != kind) return false;
        if (!Versions.TryGetValue(kind, out var known) || !known.Contains(version)) return false;
        return provider == IntegrationProvider.Webhook
            ? !string.IsNullOrWhiteSpace(targetUrl)
            : targetUrl is null;
    }
}
