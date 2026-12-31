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
        ApplyAuditUpdate(pending);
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
