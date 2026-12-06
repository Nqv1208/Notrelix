using Notrelix.Application.Features.Documents.Pages.Services;
using Notrelix.Domain.Documents.Collab;

namespace Notrelix.Application.Features.Documents.Collab.Services;

/// <summary>What one person may do in the shared document of a page right now.</summary>
public sealed record CollabAccess(Guid PageId, Guid AccountId, Guid WorkspaceId, string Mode, int Epoch, int SchemaVersion);

/// <summary>
/// Decides the collab mode of the current caller on a page. Called inside a request that already passed the
/// ViewPage gate (membership, permission, resource scope, tenancy), so it only adds the live-state facts: the
/// page is live and healthy, and edit needs the UpdatePage decision on an active page. Returns null for
/// "no live session": the page does not exist for the caller, is not live, or its shared document is unhealthy.
/// </summary>
public sealed class CollabAccessResolver
{
    private readonly Abstractions.IDocumentDbContext _context;
    private readonly IPageEditAccess _editAccess;
    private readonly ICollabSettings _settings;

    public CollabAccessResolver(Abstractions.IDocumentDbContext context, IPageEditAccess editAccess, ICollabSettings settings)
    {
        _context = context;
        _editAccess = editAccess;
        _settings = settings;
    }

    public async Task<CollabAccess?> ResolveAsync(Guid pageId, CancellationToken cancellationToken)
    {
        if (!_settings.Enabled) return null;

        var page = await _context.Pages.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == pageId && p.DeletedAt == null, cancellationToken);
        if (page is null || page.EditMode != PageEditMode.Live) return null;

        var state = await _context.PageCollabStates.AsNoTracking()
            .FirstOrDefaultAsync(s => s.PageId == pageId, cancellationToken);
        if (state is null || state.Health != PageCollabHealth.Ok) return null;

        // A trashed page takes no write whatever the caller's level; it can still be read.
        var canEdit = page.Status == PageStatus.Active && await _editAccess.CanEditAsync(pageId, cancellationToken);
        return new CollabAccess(
            page.Id, page.AccountId, page.WorkspaceId,
            canEdit ? CollabModes.Edit : CollabModes.View,
            state.Epoch, state.SchemaVersion);
    }
}
