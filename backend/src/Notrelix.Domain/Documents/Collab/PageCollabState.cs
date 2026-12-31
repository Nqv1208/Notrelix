namespace Notrelix.Domain.Documents.Collab;

/// <summary>
/// The stored shared document of one live page: its generation (<see cref="Epoch"/>), the compacted
/// <see cref="Snapshot"/>, and the counters that order the update log kept in <see cref="PageCollabUpdate"/>.
/// One row per page. Sequence numbers are allocated here under the page collab lock, so the log of a page has
/// one writer at a time.
/// </summary>
public class PageCollabState : IWorkspaceScoped
{
    /// <summary>Largest Yjs state the server stores for one page (snapshot plus live updates).</summary>
    public const int MaxStateBytes = 8 * 1024 * 1024;

    public Guid PageId { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public int Epoch { get; private set; }
    public byte[]? Snapshot { get; private set; }
    public long SnapshotSeq { get; private set; }
    public long LastSeq { get; private set; }
    public long LastProjectedSeq { get; private set; }
    public int StateBytes { get; private set; }
    public int SchemaVersion { get; private set; }
    public PageCollabHealth Health { get; private set; }
    public long? SeededFromVersion { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private PageCollabState() { }

    public static PageCollabState Start(
        Guid accountId, Guid workspaceId, Guid pageId, int schemaVersion, long? seededFromVersion, DateTimeOffset now)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(pageId);
        Guard.Positive(schemaVersion);
        return new PageCollabState
        {
            PageId = pageId,
            AccountId = accountId,
            WorkspaceId = workspaceId,
            Epoch = 1,
            SchemaVersion = schemaVersion,
            Health = PageCollabHealth.Ok,
            SeededFromVersion = seededFromVersion,
            UpdatedAt = now
        };
    }

    /// <summary>True until the first snapshot (the seed) is stored: the state then carries no shared document yet.</summary>
    public bool NeedsSeed => Snapshot is null && LastSeq == 0;

    /// <summary>
    /// Throws the shared document away and starts a new generation that is seeded again from the block rows: the
    /// rows were written by something other than the shared document. Sessions of the old generation are refused.
    /// </summary>
    public void Reset(int schemaVersion, DateTimeOffset now)
    {
        Guard.Positive(schemaVersion);
        Epoch++;
        Snapshot = null;
        SnapshotSeq = 0;
        LastSeq = 0;
        LastProjectedSeq = 0;
        StateBytes = 0;
        SchemaVersion = schemaVersion;
        Health = PageCollabHealth.Ok;
        UpdatedAt = now;
    }

    /// <summary>Records that the block rows now show the shared document up to <paramref name="seq"/>.</summary>
    public void MarkProjected(long seq, DateTimeOffset now)
    {
        LastProjectedSeq = seq;
        UpdatedAt = now;
    }

    /// <summary>Allocates the next sequence number for an appended update of <paramref name="bytes"/> bytes.</summary>
    public long AppendUpdate(int bytes, DateTimeOffset now)
    {
        Guard.Positive(bytes);
        if (StateBytes + bytes > MaxStateBytes)
        {
            Health = PageCollabHealth.Oversize;
            throw new BusinessRuleException(DocumentRuleCodes.Documents_Collab_StateTooLarge, "The shared document is too large to edit live.");
        }

        LastSeq++;
        StateBytes += bytes;
        UpdatedAt = now;
        return LastSeq;
    }

    /// <summary>
    /// Stores the compacted snapshot covering every update up to <paramref name="upToSeq"/>.
    /// <paramref name="remainingUpdateBytes"/> is what the update rows after that sequence still weigh.
    /// </summary>
    public void StoreSnapshot(byte[] snapshot, long upToSeq, long remainingUpdateBytes, DateTimeOffset now)
    {
        Guard.NotNull(snapshot);
        if (snapshot.Length + remainingUpdateBytes > MaxStateBytes)
        {
            Health = PageCollabHealth.Oversize;
            throw new BusinessRuleException(DocumentRuleCodes.Documents_Collab_StateTooLarge, "The shared document is too large to edit live.");
        }

        Snapshot = snapshot;
        SnapshotSeq = upToSeq;
        StateBytes = (int)(snapshot.Length + remainingUpdateBytes);
        UpdatedAt = now;
    }
}
