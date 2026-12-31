namespace Notrelix.Application.Features.Documents.Collab.Services;

/// <summary>Deployment settings of live co-editing. Everything is off unless <see cref="Enabled"/> is true.</summary>
public interface ICollabSettings
{
    /// <summary>The global kill switch: off, no ticket is issued or accepted and every page edits classic.</summary>
    bool Enabled { get; }

    /// <summary>The editor schema version the collab server was built with; the ticket carries it and must match exactly.</summary>
    int SchemaVersion { get; }

    /// <summary>The WebSocket address clients connect to.</summary>
    string WebSocketUrl { get; }

    TimeSpan TicketLifetime { get; }
}

/// <summary>The facts a signed ticket carries. It binds one person to one page of one tenant for a short time.</summary>
public sealed record CollabTicket(
    string Jti,
    Guid PageId,
    Guid UserId,
    Guid AccountId,
    Guid WorkspaceId,
    string Mode,
    int Epoch,
    int SchemaVersion,
    string DisplayName,
    DateTimeOffset ExpiresAt);

public interface ICollabTicketService
{
    string Issue(CollabTicket ticket);

    /// <summary>The ticket when the signature holds and it has not expired, else null. Single use is checked separately.</summary>
    CollabTicket? Verify(string token);
}

/// <summary>Makes a ticket single use across every collab server instance (Redis <c>SET NX</c> on its id).</summary>
public interface ICollabTicketReplayGuard
{
    /// <summary>True the first time a ticket id is seen, false for a replay.</summary>
    Task<bool> TryConsumeAsync(string jti, CancellationToken cancellationToken);
}

/// <summary>
/// Serializes everything that appends to or compacts the update log of one page: a second advisory-lock key
/// namespace next to <see cref="Blocks.Services.IPageBlockWriteLock"/>, held until the request transaction ends.
/// </summary>
public interface IPageCollabWriteLock
{
    Task AcquireAsync(Guid pageId, CancellationToken cancellationToken);
}

public static class CollabLimits
{
    /// <summary>Largest body the server stores for one page: a snapshot, or one merged update batch.</summary>
    public const int MaxStateBytes = Notrelix.Domain.Documents.Collab.PageCollabState.MaxStateBytes;
}

public static class CollabModes
{
    public const string Edit = "edit";
    public const string View = "view";
}

public static class CollabAuditActions
{
    public const string LiveEditingEnabled = "collab.live-editing.enabled";
    public const string TicketIssued = "collab.ticket.issued";
    public const string SessionAuthorized = "collab.session.authorized";
    public const string SessionsRevoked = "collab.sessions.revoked";
    public const string SnapshotStored = "collab.snapshot.stored";
    public const string SeedStored = "collab.seed.stored";
}

/// <summary>
/// One top-level node of the shared document, in the wire shape of a block write. A node the editor cannot
/// represent comes with no type: its stored block stays exactly as it is.
/// </summary>
public sealed record CollabBlock(Guid Id, string? Type, System.Text.Json.JsonElement? Content, System.Text.Json.JsonElement? Properties);
