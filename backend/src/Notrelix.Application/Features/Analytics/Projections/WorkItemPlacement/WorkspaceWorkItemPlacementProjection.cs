namespace Notrelix.Application.Features.Analytics.Projections.WorkItemPlacement;

/// <summary>
/// Analytics-owned derived state: the latest known current placement of one
/// Work Management item, keyed by WorkspaceId + ItemId. This is an
/// Analytics read model for placement queries — never Work source truth, and
/// never a Billing/security authority.
/// </summary>
public class WorkspaceWorkItemPlacementProjection
{
    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid BoardId { get; private set; }
    public Guid GroupId { get; private set; }
    public bool IsArchived { get; private set; }
    public long SourceRevision { get; private set; }
    public DateTimeOffset LastOccurredAt { get; private set; }

    private WorkspaceWorkItemPlacementProjection() { }

    /// <summary>
    /// Creates or re-derives the projection from a producer-owned snapshot
    /// fact at its producer revision.
    /// </summary>
    public static WorkspaceWorkItemPlacementProjection Upsert(
        Guid accountId,
        Guid workspaceId,
        Guid itemId,
        Guid boardId,
        Guid groupId,
        bool isArchived,
        long revision,
        DateTimeOffset lastOccurredAt)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(itemId);

        return new WorkspaceWorkItemPlacementProjection
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            WorkspaceId = workspaceId,
            ItemId = itemId,
            BoardId = boardId,
            GroupId = groupId,
            IsArchived = isArchived,
            SourceRevision = revision,
            LastOccurredAt = lastOccurredAt,
        };
    }

    /// <summary>
    /// Makes the row equal to the producer's placement. An equal revision is
    /// applied too: it repairs a row that drifted at the same revision. A
    /// strictly older snapshot is refused, so a late read can never put an
    /// older placement back. Returns true when the row changed.
    /// </summary>
    public bool Reconcile(
        Guid boardId,
        Guid groupId,
        bool isArchived,
        long revision,
        DateTimeOffset lastOccurredAt)
    {
        if (revision < SourceRevision)
            return false;

        if (BoardId == boardId && GroupId == groupId && IsArchived == isArchived
            && SourceRevision == revision && LastOccurredAt == lastOccurredAt)
            return false;

        BoardId = boardId;
        GroupId = groupId;
        IsArchived = isArchived;
        SourceRevision = revision;
        LastOccurredAt = lastOccurredAt;
        return true;
    }
}
