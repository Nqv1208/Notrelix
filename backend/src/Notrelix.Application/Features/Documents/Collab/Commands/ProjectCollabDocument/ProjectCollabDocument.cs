using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Blocks.Services;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Application.Features.Documents.Versions.Services;
using Notrelix.Domain.Documents.Versions;

namespace Notrelix.Application.Features.Documents.Collab.Commands.ProjectCollabDocument;

/// <summary>
/// Makes the block rows of a live page show its shared document: search, versions, export, mentions, comment
/// anchors, backlinks and page events keep reading rows. The collab server sends the whole document in order,
/// covering the update log up to <paramref name="Seq"/>; only what differs is written, so a retry is a no-op.
/// Runs as the last contributor and needs the UpdatePage decision for that person now.
/// </summary>
public record ProjectCollabDocumentCommand(Guid PageId, int Epoch, long Seq, IReadOnlyList<CollabBlock> Blocks)
    : ICommand<Result<CollabProjectionDto>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.UpdatePage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

/// <param name="Refused">Ids another page holds, or that the document repeats: the caller gives those blocks new ids and projects again.</param>
/// <param name="Unwritten">New blocks of a type this API cannot store. Both empty means the rows show the whole document.</param>
public sealed record CollabProjectionDto(IReadOnlyList<Guid> Refused, IReadOnlyList<Guid> Unwritten)
{
    public static readonly CollabProjectionDto Complete = new([], []);
}

public sealed class ProjectCollabDocumentCommandValidator : AbstractValidator<ProjectCollabDocumentCommand>
{
    public ProjectCollabDocumentCommandValidator()
    {
        RuleFor(x => x.PageId).NotEmpty();
        RuleFor(x => x.Seq).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Blocks).NotNull().Must(b => b.All(block => block.Id != Guid.Empty));
    }
}

public sealed class ProjectCollabDocumentCommandHandler : IRequestHandler<ProjectCollabDocumentCommand, Result<CollabProjectionDto>>
{
    /// <summary>A page larger than this that loses more than half its blocks at once gets a history entry first.</summary>
    public const int LargePageBlocks = 20;

    private readonly IDocumentDbContext _context;
    private readonly CollabStateLoader _states;
    private readonly IPageBlockWriteLock _blockLock;
    private readonly IPageCollabWriteLock _collabLock;
    private readonly IPageVersionRecorder _recorder;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _time;

    public ProjectCollabDocumentCommandHandler(
        IDocumentDbContext context,
        CollabStateLoader states,
        IPageBlockWriteLock blockLock,
        IPageCollabWriteLock collabLock,
        IPageVersionRecorder recorder,
        ICurrentRequestContext requestContext,
        IDateTimeProvider time)
    {
        _context = context;
        _states = states;
        _blockLock = blockLock;
        _collabLock = collabLock;
        _recorder = recorder;
        _requestContext = requestContext;
        _time = time;
    }

    public async Task<Result<CollabProjectionDto>> Handle(ProjectCollabDocumentCommand request, CancellationToken ct)
    {
        await _blockLock.AcquireAsync(request.PageId, ct);
        await _collabLock.AcquireAsync(request.PageId, ct);
        var state = await _states.FindAsync(request.PageId, track: true, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);
        if (state.Epoch != request.Epoch || request.Seq > state.LastSeq) return Result<CollabProjectionDto>.Failure(CollabErrors.EpochMismatch);
        // Another collab server already projected a newer document.
        if (request.Seq < state.LastProjectedSeq) return Result<CollabProjectionDto>.Success(CollabProjectionDto.Complete);

        var page = await _context.Pages.FirstOrDefaultAsync(p => p.Id == request.PageId && p.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);
        if (page.Status != PageStatus.Active) return Result<CollabProjectionDto>.Success(CollabProjectionDto.Complete);

        var userId = _requestContext.UserId;
        var now = _time.UtcNow;

        // Deleted rows too: undo brings a block back under its own id. The tenant filter goes with the soft-delete
        // filter, so the account and workspace of the page are stated here.
        var all = await _context.Blocks
            .IgnoreQueryFilters()
            .Where(b => b.PageId == request.PageId && b.AccountId == page.AccountId && b.WorkspaceId == page.WorkspaceId)
            .ToListAsync(ct);
        var byId = all.ToDictionary(b => b.Id);
        var live = all.Where(b => !b.IsDeleted).ToList();

        var newIds = request.Blocks.Where(b => !byId.ContainsKey(b.Id)).Select(b => b.Id).ToList();
        // An id that belongs to a block of another page is not this document's to write.
        var foreign = (await _context.Blocks.IgnoreQueryFilters()
            .Where(b => newIds.Contains(b.Id)).Select(b => b.Id).ToListAsync(ct)).ToHashSet();
        var wanted = request.Blocks
            .Where(b => !foreign.Contains(b.Id) && (b.Type is not null || byId.ContainsKey(b.Id)))
            .DistinctBy(b => b.Id).ToList();
        // A repeated id keeps its first block; the others are answered back like an id another page holds.
        var refused = foreign.Concat(request.Blocks.GroupBy(b => b.Id).Where(g => g.Count() > 1).Select(g => g.Key))
            .Distinct().ToList();
        var keep = wanted.Select(b => b.Id).ToHashSet();
        var unwritten = request.Blocks
            .Where(b => !foreign.Contains(b.Id) && !keep.Contains(b.Id))
            .Select(b => b.Id).Distinct().ToList();

        var doomed = live.Where(b => !keep.Contains(b.Id)).ToList();
        if (live.Count > LargePageBlocks && doomed.Count * 2 > live.Count)
            await _recorder.AddAsync(page, live, userId, DocumentVersionKind.Automatic, "Before a large live edit", now, ct);

        var set = new PageBlockSet(page.AccountId, page.WorkspaceId, page.Id, live);
        var tracker = new BlockSaveTracker();
        var saved = new List<Block>();

        // A block whose parent is leaving moves to the page root before its parent goes.
        foreach (var block in live.Where(b => keep.Contains(b.Id) && b.ParentId is { } parent && !keep.Contains(parent)))
        {
            tracker.Before(block);
            block.MoveToRoot(set.PositionFor(null, null, null, block.Id), userId, now);
            saved.Add(block);
        }

        foreach (var block in doomed)
        {
            block.Delete(userId, now);
            set.Remove(block);
            tracker.Deleted();
        }

        foreach (var item in wanted)
        {
            var type = item.Type is { } name ? PageBlockSet.ParseType(name) : (BlockType?)null;
            var content = PageBlockSet.ContentOf(item.Content);
            var properties = PageBlockSet.PropertiesOf(item.Properties);

            if (byId.TryGetValue(item.Id, out var existing))
            {
                tracker.Before(existing);
                if (existing.IsDeleted)
                {
                    existing.Restore(userId, now);
                    if (existing.ParentId is { } gone && set.Find(gone) is null)
                        existing.MoveToRoot(set.PositionFor(null, null, null, existing.Id), userId, now);
                    set.Add(existing);
                }

                if (type is not null) existing.Edit(type, content, properties, userId, now);
            }
            else
            {
                existing = Block.CreateRoot(
                    page.AccountId, page.WorkspaceId, page.Id, type!.Value,
                    content ?? BlockContent.Create(JsonValue.EmptyObject()),
                    set.PositionFor(null, null, null, null), userId, now, properties, item.Id);
                _context.Blocks.Add(existing);
                set.Add(existing);
                byId[item.Id] = existing;
            }

            saved.Add(existing);
        }

        Order(set, wanted, newIds.ToHashSet(), userId, now);
        set.EnsureWithinLimit();
        tracker.Complete(page, saved, userId, now);
        // Only a complete write moves the mark: what is missing stays owed by the shared document.
        if (refused.Count == 0 && unwritten.Count == 0) state.MarkProjected(request.Seq, now);
        return Result<CollabProjectionDto>.Success(new CollabProjectionDto(refused, unwritten));
    }

    /// <summary>
    /// Puts siblings in document order, moving as few as possible: the longest run already in order stays, and
    /// every other block goes right after the one before it.
    /// </summary>
    private static void Order(PageBlockSet set, List<CollabBlock> wanted, HashSet<Guid> created, Guid userId, DateTimeOffset now)
    {
        foreach (var siblings in wanted.Select(w => set.Find(w.Id)!).GroupBy(b => b.ParentId))
        {
            var ordered = siblings.ToList();
            var stay = LongestOrdered(ordered.Where(b => !created.Contains(b.Id)).ToList());
            Block? previous = null;
            foreach (var block in ordered)
            {
                if (!stay.Contains(block.Id))
                {
                    var first = previous is null ? set.Siblings(block.ParentId, block.Id).FirstOrDefault() : null;
                    set.Place(block, block.ParentId, previous?.Id, null, userId, now, first?.Id);
                }

                previous = block;
            }
        }
    }

    /// <summary>The ids of a longest subsequence whose sort keys already increase.</summary>
    private static HashSet<Guid> LongestOrdered(List<Block> blocks)
    {
        var tails = new List<int>();
        var before = new int[blocks.Count];
        for (var i = 0; i < blocks.Count; i++)
        {
            var low = 0;
            var high = tails.Count;
            while (low < high)
            {
                var mid = (low + high) / 2;
                if (string.CompareOrdinal(blocks[tails[mid]].Position.Value, blocks[i].Position.Value) < 0) low = mid + 1;
                else high = mid;
            }

            before[i] = low > 0 ? tails[low - 1] : -1;
            if (low == tails.Count) tails.Add(i);
            else tails[low] = i;
        }

        var kept = new HashSet<Guid>();
        for (var i = tails.Count == 0 ? -1 : tails[^1]; i >= 0; i = before[i]) kept.Add(blocks[i].Id);
        return kept;
    }
}
