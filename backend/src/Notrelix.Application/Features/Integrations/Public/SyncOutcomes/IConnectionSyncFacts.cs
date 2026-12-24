namespace Notrelix.Application.Features.Integrations.Public.SyncOutcomes;

/// <param name="Provider">The catalog key of the provider, e.g. <c>slack</c>.</param>
/// <param name="SyncHealth">One word of the closed sync health set the connection screens show.</param>
/// <param name="Syncs">Deliveries that finished in the window, delivered or given up on; null when the provider keeps no count.</param>
/// <param name="Failures">The finished deliveries that were given up on; null when the provider keeps no count.</param>
/// <param name="LastSuccessAt">When the last sync succeeded, at any time; null when none has.</param>
public sealed record ConnectionSyncFact(
    Guid ConnectionId, string Provider, string SyncHealth, int? Syncs, int? Failures, DateTimeOffset? LastSuccessAt);

/// <summary>
/// Integrations-published fact for Analytics: how the syncs of each connection of a Workspace went. It covers the connections the
/// integrations screen lists (not deleted, not disconnected) and carries no token, secret, address, error text or payload.
/// Integrations stays the owner of the sync truth and nothing here retries or changes a sync.
/// </summary>
/// <remarks>
/// A sync is one outgoing delivery (webhook, Slack), counted once it is delivered or given up on; one still waiting or retrying,
/// or skipped because the connection was not usable, is not a sync that finished. A calendar connection keeps only the state of
/// its last run, not a row per run, so its counts are null (unknown), never zero.
/// </remarks>
public interface IConnectionSyncFacts
{
    /// <param name="since">Deliveries queued at or after this instant count.</param>
    /// <param name="connectionId">When set, only this connection.</param>
    Task<IReadOnlyList<ConnectionSyncFact>> ListAsync(
        Guid workspaceId, DateTimeOffset since, DateTimeOffset now, Guid? connectionId, CancellationToken cancellationToken);
}
