namespace Notrelix.Domain.Integrations.Repositories;

/// <summary>
/// A GitHub repository a workspace listens to through a connection. The provider delivers its events to
/// <see cref="WebhookPath"/>; the signing secret is derived from that path and never stored.
/// </summary>
public class RepositoryLink : SoftDeletableAggregateRoot, IWorkspaceScoped
{
    public const int MaxRepositoryLength = 200;

    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid ConnectionId { get; private set; }

    /// <summary>"owner/name" as the provider spells it.</summary>
    public string Repository { get; private set; } = null!;
    public string WebhookPath { get; private set; } = null!;
    public long ProviderHookId { get; private set; }

    /// <summary>The board whose items mirror the repository's issues; null while issue sync is off.</summary>
    public Guid? BoardId { get; private set; }

    /// <summary>When the current board was chosen; issues created from then on are mirrored.</summary>
    public DateTimeOffset? SyncStartedAt { get; private set; }

    /// <summary>Why issue sync stopped (a stable code), or null while it runs.</summary>
    public string? SyncStoppedReason { get; private set; }

    /// <summary>GitHub asked for no calls before this time.</summary>
    public DateTimeOffset? ProviderRetryAt { get; private set; }

    private RepositoryLink() : base() { }

    public static RepositoryLink Create(
        Guid accountId, Guid workspaceId, Guid connectionId, string repository, string webhookPath, long providerHookId,
        Guid createdBy, DateTimeOffset createdAt)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(connectionId);
        Guard.NotNullOrWhiteSpace(repository);
        Guard.NotNullOrWhiteSpace(webhookPath);

        var link = new RepositoryLink
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            ConnectionId = connectionId,
            Repository = repository,
            WebhookPath = webhookPath,
            ProviderHookId = providerHookId,
        };
        link.SetAuditOnCreate(createdBy, createdAt);
        return link;
    }

    public void SyncWith(Guid? boardId, Guid by, DateTimeOffset at)
    {
        Guard.NotEmpty(by);
        var pending = PrepareAuditUpdate(by, at);
        if (BoardId != boardId) SyncStartedAt = boardId is null ? null : at;
        BoardId = boardId;
        SyncStoppedReason = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>Listens through another connection after the old one was disconnected. The id stays, so its rules keep working.</summary>
    public void MoveTo(Guid connectionId, string webhookPath, long providerHookId, Guid by, DateTimeOffset at)
    {
        EnsureNotDeleted();
        Guard.NotEmpty(connectionId);
        Guard.NotNullOrWhiteSpace(webhookPath);

        var pending = PrepareAuditUpdate(by, at);
        ConnectionId = connectionId;
        WebhookPath = webhookPath;
        ProviderHookId = providerHookId;
        // Writes run as whoever linked, who may have no rights on the old board: they choose one again. Pairs are kept.
        BoardId = null;
        SyncStartedAt = null;
        SyncStoppedReason = null;
        ProviderRetryAt = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>Says why sync stopped, or with null that it runs again. No change, no new version.</summary>
    public void NoteSync(string? stoppedReason)
    {
        if (SyncStoppedReason == stoppedReason) return;
        SyncStoppedReason = stoppedReason;
        IncrementVersion();
    }

    public void DeferProvider(DateTimeOffset until)
    {
        ProviderRetryAt = until;
        IncrementVersion();
    }

    public void Unlink(Guid by, DateTimeOffset at)
    {
        Guard.NotEmpty(by);
        if (IsDeleted) return;
        ApplyDeletion(PrepareDeletion(by, at, null));
        IncrementVersion();
    }
}
