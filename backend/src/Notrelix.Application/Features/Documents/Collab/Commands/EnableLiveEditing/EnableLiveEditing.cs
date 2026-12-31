using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Blocks.Services;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Domain.Documents.Collab;

namespace Notrelix.Application.Features.Documents.Collab.Commands.EnableLiveEditing;

/// <summary>
/// Hands one page to the live co-editing path. The page keeps its block rows untouched: the shared document is
/// seeded from them by the collab server on first load. Nothing happens unless live editing is switched on for
/// the deployment, and a page that is already live answers the same success (retry safe).
/// </summary>
public record EnableLiveEditingCommand(Guid PageId)
    : ICommand<Result<LiveEditingDto>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.UpdatePage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

/// <param name="EditMode"><c>live</c> once enabled.</param>
public sealed record LiveEditingDto(Guid PageId, string EditMode, int Epoch);

public sealed class EnableLiveEditingCommandValidator : AbstractValidator<EnableLiveEditingCommand>
{
    public EnableLiveEditingCommandValidator() => RuleFor(x => x.PageId).NotEmpty();
}

public sealed class EnableLiveEditingCommandHandler : IRequestHandler<EnableLiveEditingCommand, Result<LiveEditingDto>>
{
    private readonly IDocumentDbContext _context;
    private readonly IPageBlockWriteLock _blockLock;
    private readonly IPageCollabWriteLock _collabLock;
    private readonly ICollabSettings _settings;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _time;
    private readonly IAuditService _audit;

    public EnableLiveEditingCommandHandler(
        IDocumentDbContext context,
        IPageBlockWriteLock blockLock,
        IPageCollabWriteLock collabLock,
        ICollabSettings settings,
        ICurrentRequestContext requestContext,
        IDateTimeProvider time,
        IAuditService audit)
    {
        _context = context;
        _blockLock = blockLock;
        _collabLock = collabLock;
        _settings = settings;
        _requestContext = requestContext;
        _time = time;
        _audit = audit;
    }

    public async Task<Result<LiveEditingDto>> Handle(EnableLiveEditingCommand request, CancellationToken ct)
    {
        if (!_settings.Enabled) throw new NotFoundException(nameof(Page), request.PageId);

        // The block lock gives "no classic save is in flight": a REST save holds it until its transaction ends.
        await _blockLock.AcquireAsync(request.PageId, ct);
        await _collabLock.AcquireAsync(request.PageId, ct);

        var page = await _context.Pages.FirstOrDefaultAsync(p => p.Id == request.PageId && p.DeletedAt == null, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);

        var existing = await _context.PageCollabStates.FirstOrDefaultAsync(s => s.PageId == page.Id, ct);
        if (page.EditMode == PageEditMode.Live && existing is not null)
            return Result<LiveEditingDto>.Success(new LiveEditingDto(page.Id, "live", existing.Epoch));

        var now = _time.UtcNow;
        var userId = _requestContext.UserId;
        page.EnableLiveEditing(userId, now);

        var seededFrom = await _context.Blocks.AsNoTracking()
            .Where(b => b.PageId == page.Id && b.DeletedAt == null)
            .MaxAsync(b => (long?)b.Version, ct);
        // A page that went back to classic has an old shared document: drop it and seed from today's rows.
        var state = existing;
        if (state is null)
        {
            state = PageCollabState.Start(page.AccountId, page.WorkspaceId, page.Id, _settings.SchemaVersion, seededFrom, now);
            _context.PageCollabStates.Add(state);
        }
        else
        {
            await _context.PageCollabUpdates.Where(u => u.PageId == page.Id).ExecuteDeleteAsync(ct);
            state.Reset(_settings.SchemaVersion, now);
        }

        await _audit.RecordAsync(
            page.WorkspaceId, userId, CollabAuditActions.LiveEditingEnabled,
            ResourceRef.Create(ResourceKind.Create("documents.page"), page.Id),
            AuditMetadata.Create(), AuditSeverity.Info, cancellationToken: ct);
        return Result<LiveEditingDto>.Success(new LiveEditingDto(page.Id, "live", state.Epoch));
    }
}
