using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Domain.Documents.Collab;

namespace Notrelix.Application.Features.Documents.Collab.Services;

/// <summary>The one answer for "this call names another generation of the shared document".</summary>
public static class CollabErrors
{
    public static readonly ApplicationError EpochMismatch = new(
        "documents.collab.epoch-mismatch", "The shared document was reset; reload the page.", ApplicationErrorType.Conflict);

    public static readonly ApplicationError SnapshotStale = new(
        "documents.collab.snapshot-stale", "A newer snapshot is already stored; reload the state.", ApplicationErrorType.Conflict);

    public static readonly ApplicationError TooLarge = new(
        "documents.collab.too-large", "The shared document is too large to edit live.", ApplicationErrorType.BusinessRule);
}

/// <summary>Loads the stored shared document of a live page for a caller that already passed the page gate.</summary>
public sealed class CollabStateLoader
{
    private readonly IDocumentDbContext _context;
    private readonly ICollabSettings _settings;

    public CollabStateLoader(IDocumentDbContext context, ICollabSettings settings)
    {
        _context = context;
        _settings = settings;
    }

    /// <summary>The state of a live, healthy page, tracked for update when <paramref name="track"/>; else null (404 to the caller).</summary>
    public async Task<PageCollabState?> FindAsync(Guid pageId, bool track, CancellationToken cancellationToken)
    {
        if (!_settings.Enabled) return null;

        var page = await _context.Pages.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == pageId && p.DeletedAt == null, cancellationToken);
        if (page is null || page.EditMode != PageEditMode.Live) return null;

        var states = track ? _context.PageCollabStates : _context.PageCollabStates.AsNoTracking();
        var state = await states.FirstOrDefaultAsync(s => s.PageId == pageId, cancellationToken);
        return state is { Health: PageCollabHealth.Ok } ? state : null;
    }
}
