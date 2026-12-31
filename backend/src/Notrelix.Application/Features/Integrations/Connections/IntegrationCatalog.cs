namespace Notrelix.Application.Features.Integrations.Connections;

/// <summary>How a provider of the catalog is connected.</summary>
public enum IntegrationConnectMethod
{
    /// <summary>The provider's authorization page, through the backend redirect flow.</summary>
    OAuth,

    /// <summary>An address the backend delivers to, signed with a secret the backend generates.</summary>
    Webhook,
}

/// <summary>One provider the workspace can connect.</summary>
public sealed record IntegrationCatalogEntry(string Key, IntegrationProvider Provider, IntegrationConnectMethod Method);

/// <summary>The providers a workspace can connect (Google Calendar, Slack, GitHub, an outgoing webhook) and the ones announced as coming soon.</summary>
public static class IntegrationCatalog
{
    public const string GoogleCalendar = "google-calendar";
    public const string Slack = "slack";
    public const string Webhook = "webhook";
    public const string GitHub = "github";

    public static IReadOnlyList<IntegrationCatalogEntry> All { get; } =
    [
        new(GoogleCalendar, IntegrationProvider.Google, IntegrationConnectMethod.OAuth),
        new(Slack, IntegrationProvider.Slack, IntegrationConnectMethod.OAuth),
        new(GitHub, IntegrationProvider.Github, IntegrationConnectMethod.OAuth),
        new(Webhook, IntegrationProvider.Webhook, IntegrationConnectMethod.Webhook),
    ];

    public const string MicrosoftOneDriveSharePoint = "microsoft-onedrive-sharepoint";
    public const string MicrosoftTeams = "microsoft-teams";
    public const string PowerBi = "power-bi";

    /// <summary>
    /// UC-INT-A02: providers the catalog announces and cannot connect yet. They have no adapter, so they are not in
    /// <see cref="All"/>: nothing can be authorized, connected or stored for them.
    /// </summary>
    public static IReadOnlyList<string> ComingSoon { get; } = [MicrosoftOneDriveSharePoint, MicrosoftTeams, PowerBi];

    public static bool IsComingSoon(string? key)
        => ComingSoon.Contains(key ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    public static IntegrationCatalogEntry? Find(string? key)
        => All.FirstOrDefault(entry => string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase));

    public static string KeyOf(IntegrationProvider provider)
        => All.FirstOrDefault(entry => entry.Provider == provider)?.Key ?? provider.ToString().ToLowerInvariant();
}

/// <summary>One catalog card. A provider that is <see cref="ComingSoon"/> is announced only: it is never configured and has no Connect.</summary>
public sealed record IntegrationCatalogEntryDto(string Provider, bool Configured, bool ComingSoon = false);

public sealed record IntegrationConnectionDto(
    Guid Id,
    string Provider,
    string Status,
    Guid ConnectedBy,
    DateTimeOffset ConnectedAt,
    DateTimeOffset? LastSuccessAt,
    DateTimeOffset? LastErrorAt,
    string? LastError,
    string? TargetUrl,
    string SyncHealth,
    long Version,
    string? ProviderAccountName = null);

/// <summary>
/// One connection in detail. The base carries the status, the last success and error, and the address; Scopes are the granted
/// scope names; MissingPermissions are the codes of <see cref="IntegrationPermissions"/> the provider still has to be asked for.
/// </summary>
public sealed record IntegrationConnectionDetailDto(
    IntegrationConnectionDto Connection, IReadOnlyList<string> Scopes, IReadOnlyList<string> MissingPermissions);

/// <summary><paramref name="HasRoom"/>: the plan allows one more connection here; null when Billing cannot answer. No plan figure.</summary>
public sealed record IntegrationsOverviewDto(
    IReadOnlyList<IntegrationCatalogEntryDto> Catalog,
    IReadOnlyList<IntegrationConnectionDto> Connections,
    bool? HasRoom);

public sealed record CreatedWebhookConnectionDto(IntegrationConnectionDto Connection, string SigningSecret);

public sealed record IntegrationAuthorizationDto(string AuthorizeUrl);

public sealed record IntegrationTestDto(Guid DeliveryId);

public static class IntegrationConnectionMapper
{
    public static IntegrationConnectionDto ToDto(IntegrationConnection connection) => new(
        connection.Id,
        IntegrationCatalog.KeyOf(connection.Provider),
        connection.Status switch
        {
            IntegrationConnectionStatus.Active => "active",
            IntegrationConnectionStatus.Paused => "paused",
            _ => "error",
        },
        connection.CreatedBy ?? Guid.Empty,
        connection.CreatedAt,
        connection.LastSuccessAt,
        connection.LastErrorAt,
        connection.ErrorDetail,
        connection.TargetUrl,
        IntegrationSyncHealth.Of(connection),
        connection.Version,
        connection.ProviderAccountName ?? connection.ProviderAccountId);
}
