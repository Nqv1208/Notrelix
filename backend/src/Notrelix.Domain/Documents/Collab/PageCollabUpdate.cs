namespace Notrelix.Domain.Documents.Collab;

/// <summary>
/// One merged batch of Yjs updates of a live page, written by the collab server at most once per second.
/// The key is (page, epoch, seq); the body is the opaque Yjs v1 update, never read by the server.
/// </summary>
public class PageCollabUpdate : IWorkspaceScoped
{
    public Guid PageId { get; private set; }
    public int Epoch { get; private set; }
    public long Seq { get; private set; }
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public byte[] Update { get; private set; } = [];
    public Guid[] ActorUserIds { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }

    private PageCollabUpdate() { }

    public static PageCollabUpdate Create(
        PageCollabState state, long seq, byte[] update, IReadOnlyCollection<Guid> actorUserIds, DateTimeOffset now)
    {
        Guard.NotNull(state);
        Guard.NotNull(update);
        return new PageCollabUpdate
        {
            PageId = state.PageId,
            Epoch = state.Epoch,
            Seq = seq,
            AccountId = state.AccountId,
            WorkspaceId = state.WorkspaceId,
            Update = update,
            ActorUserIds = actorUserIds.Distinct().ToArray(),
            CreatedAt = now
        };
    }
}
