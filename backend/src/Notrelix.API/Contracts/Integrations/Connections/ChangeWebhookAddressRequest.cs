namespace Notrelix.API.Contracts.Integrations.Connections;

/// <summary>Url is the new address; ExpectedVersion is the connection version the caller read, and a stale one is refused with 412.</summary>
public record ChangeWebhookAddressRequest(string Url, long ExpectedVersion);
