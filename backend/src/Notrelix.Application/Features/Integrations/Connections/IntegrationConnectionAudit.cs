namespace Notrelix.Application.Features.Integrations.Connections;

/// <summary>
/// The audit rows a connection's lifecycle handlers write. Each row is added to the same unit of work as the change, so it
/// commits with it or not at all. The row names the connection, its provider and the action; it never carries a token, a
/// signing secret, a secret reference or a URL with credentials (the caller passes only ids and enum names).
/// The reader is <c>ListConnectionActivity</c>, which filters on the connection resource kind and id.
/// </summary>
public static class IntegrationConnectionAudit
{
    public const string ConnectionResourceKind = "integrations.connection";

    public const string Connected = "IntegrationConnected";
    public const string Reauthorized = "IntegrationReauthorized";
    public const string Paused = "IntegrationPaused";
    public const string Resumed = "IntegrationResumed";
    /// <summary>The row names the connection only: an address can carry a token in its query, so it is never recorded.</summary>
    public const string AddressChanged = "IntegrationAddressChanged";
    public const string Disconnected = "IntegrationDisconnected";
    public const string CalendarLinked = "IntegrationCalendarLinked";

    /// <summary>The row names the item by id only: the title is the person's text and is never copied into the audit.</summary>
    public const string CalendarItemPushed = "IntegrationCalendarItemPushed";

    /// <summary>The provider refused the refresh token, so the grant is over and the connection needs reauthorization.</summary>
    public const string GrantEnded = "IntegrationGrantEnded";

    /// <summary>Recorded before this audit existed: the name is kept so the rows already written still read as one kind.</summary>
    public const string SecretRegenerated = "RegenerateWebhookSecret";

    public static Task RecordAsync(
        IAuditService audit,
        Guid workspaceId,
        Guid actorId,
        IntegrationConnection connection,
        string action,
        CancellationToken cancellationToken,
        object? facts = null)
    {
        return audit.RecordAsync(
            workspaceId,
            actorId,
            action,
            ResourceRef.Create(ResourceKind.Create(ConnectionResourceKind), connection.Id, workspaceId),
            AuditMetadata.Create(),
            AuditSeverity.Info,
            cancellationToken: cancellationToken,
            change: new AuditChange(
                null,
                null,
                null,
                facts is null
                    ? new { connectionId = connection.Id, provider = connection.Provider.ToString() }
                    : new { connectionId = connection.Id, provider = connection.Provider.ToString(), facts }));
    }
}
