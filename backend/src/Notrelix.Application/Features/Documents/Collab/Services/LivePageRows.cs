using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Domain.Documents.Collab;

namespace Notrelix.Application.Features.Documents.Collab.Services;

/// <summary>
/// Keeps the block rows of a live page and its shared document one truth for writers that are not the shared
/// document. Call it under the page block lock. With live editing off, or a shared document that can no longer
/// be edited, the page goes back to classic writes.
/// </summary>
public sealed class LivePageRows
{
    public const string LiveEditingCode = "documents.page.live-editing";

    private readonly IDocumentDbContext _context;
    private readonly ICollabSettings _settings;
    private readonly IPageCollabWriteLock _lock;
    private readonly IAccessChangeSignal _signal;

    public LivePageRows(IDocumentDbContext context, ICollabSettings settings, IPageCollabWriteLock collabLock, IAccessChangeSignal signal)
    {
        _context = context;
        _settings = settings;
        _lock = collabLock;
        _signal = signal;
    }

    /// <summary>A classic block write: refused while the page is being edited live, so it never overwrites live content.</summary>
    public async Task EnsureClassicWriteAsync(Page page, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        if (page.EditMode != PageEditMode.Live) return;
        if (await HealthyStateAsync(page.Id, ct) is not null)
            throw new ConflictException("This page is being edited live. Reload it to join.", LiveEditingCode);
        page.DisableLiveEditing(userId, now);
    }

    /// <summary>
    /// The rows were replaced on purpose (a version restore): the shared document starts again from them, and
    /// everyone on the page is re-checked and reloads.
    /// </summary>
    public async Task ReplacedByRowsAsync(Page page, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        if (page.EditMode != PageEditMode.Live) return;
        await _lock.AcquireAsync(page.Id, ct);
        if (await HealthyStateAsync(page.Id, ct) is not { } state)
        {
            page.DisableLiveEditing(userId, now);
            return;
        }

        await RetireAsync(state, userId, now, ct);
        _signal.Page(page.Id);
    }

    /// <summary>
    /// Starts a new generation. While the rows show everything stored, the old one is deleted; otherwise its
    /// snapshot and updates are kept under the old epoch, because the server cannot read them and they may hold
    /// text that is nowhere else.
    /// </summary>
    public async Task RetireAsync(PageCollabState state, Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        if (state.LastSeq == state.LastProjectedSeq)
            await _context.PageCollabUpdates.Where(u => u.PageId == state.PageId && u.Epoch == state.Epoch).ExecuteDeleteAsync(ct);
        else
        {
            // Only the newest retired generation is kept, so a page restored many times does not grow without end.
            await _context.PageCollabUpdates.Where(u => u.PageId == state.PageId && u.Epoch < state.Epoch).ExecuteDeleteAsync(ct);
            // Compaction removed the rows the snapshot covers, so its sequence number is free.
            if (state.Snapshot is { } snapshot)
                _context.PageCollabUpdates.Add(PageCollabUpdate.Create(state, state.SnapshotSeq, snapshot, [userId], now));
        }

        state.Reset(_settings.SchemaVersion, now);
    }

    private async Task<PageCollabState?> HealthyStateAsync(Guid pageId, CancellationToken ct)
    {
        if (!_settings.Enabled) return null;
        var state = await _context.PageCollabStates.FirstOrDefaultAsync(s => s.PageId == pageId, ct);
        return state is { Health: PageCollabHealth.Ok } ? state : null;
    }
}
