namespace Notrelix.Domain.Integrations.Repositories;

/// <summary>
/// One GitHub issue and the board item that mirrors it. The hashes are what both sides last agreed on: a value equal to
/// them is an echo and changes nothing, so a change never goes back where it came from.
/// </summary>
public class RepositoryIssueLink : AggregateRoot, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid RepositoryLinkId { get; private set; }
    public int IssueNumber { get; private set; }
    public Guid ItemId { get; private set; }

    public string TitleHash { get; private set; } = null!;
    public string BodyHash { get; private set; } = null!;
    public bool Closed { get; private set; }

    /// <summary>Set when Notrelix holds less than GitHub does (cut or cleaned text), so it is never written back.</summary>
    public bool TitleFrozen { get; private set; }
    public bool BodyFrozen { get; private set; }

    /// <summary>The item version last looked at; 0 when the item still has something to send.</summary>
    public long ItemVersion { get; private set; }

    /// <summary>The issue's own updated time last applied; an older delivery is out of order.</summary>
    public DateTimeOffset IssueUpdatedAt { get; private set; }

    /// <summary>True once the issue or the item is gone: nothing syncs, and nothing is deleted.</summary>
    public bool Detached { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public DateTimeOffset? LastConflictAt { get; private set; }

    private RepositoryIssueLink() : base() { }

    public static RepositoryIssueLink Create(
        Guid accountId, Guid workspaceId, Guid repositoryLinkId, int issueNumber, Guid itemId,
        Guid createdBy, DateTimeOffset createdAt)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(repositoryLinkId);
        Guard.NotEmpty(itemId);

        var link = new RepositoryIssueLink
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            RepositoryLinkId = repositoryLinkId,
            IssueNumber = issueNumber,
            ItemId = itemId,
        };
        link.SetAuditOnCreate(createdBy, createdAt);
        return link;
    }

    /// <summary>Records what both sides now hold.</summary>
    public void Agree(string titleHash, string bodyHash, bool closed, bool titleFrozen, bool bodyFrozen,
        long itemVersion, DateTimeOffset issueUpdatedAt)
    {
        TitleHash = titleHash;
        BodyHash = bodyHash;
        Closed = closed;
        TitleFrozen = titleFrozen;
        BodyFrozen = bodyFrozen;
        ItemVersion = itemVersion;
        if (issueUpdatedAt > IssueUpdatedAt) IssueUpdatedAt = issueUpdatedAt;
        NextAttemptAt = null;
        IncrementVersion();
    }

    /// <summary>The repository was linked again: the pair moves to the live link, so a repeat creates nothing.</summary>
    public void Rehome(Guid repositoryLinkId)
    {
        Guard.NotEmpty(repositoryLinkId);
        if (RepositoryLinkId == repositoryLinkId) return;
        RepositoryLinkId = repositoryLinkId;
        IncrementVersion();
    }

    public void NoteConflict(DateTimeOffset at)
    {
        LastConflictAt = at;
        IncrementVersion();
    }

    public void Defer(DateTimeOffset until)
    {
        NextAttemptAt = until;
        IncrementVersion();
    }

    public void Detach()
    {
        Detached = true;
        IncrementVersion();
    }
}
