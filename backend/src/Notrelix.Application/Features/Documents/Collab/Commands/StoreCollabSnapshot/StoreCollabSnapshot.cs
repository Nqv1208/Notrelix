using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Domain.Documents.Collab;

namespace Notrelix.Application.Features.Documents.Collab.Commands.StoreCollabSnapshot;

/// <summary>
/// Stores the compacted Yjs state of a live page and deletes the update rows it covers, atomically. With
/// <c>UpToSeq = 0</c> it is the seed: the first writer wins and a second server that seeded at the same moment
/// is told to reload, so a page never gets two copies of its blocks. Gated like reading the page: compaction
/// changes no content, and the last person to leave may be a viewer.
/// </summary>
public record StoreCollabSnapshotCommand(Guid PageId, int Epoch, long UpToSeq, byte[] Snapshot)
    : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

public sealed class StoreCollabSnapshotCommandValidator : AbstractValidator<StoreCollabSnapshotCommand>
{
    public StoreCollabSnapshotCommandValidator()
    {
        RuleFor(x => x.PageId).NotEmpty();
        RuleFor(x => x.UpToSeq).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Snapshot).NotEmpty().Must(s => s.Length <= PageCollabState.MaxStateBytes);
    }
}

public sealed class StoreCollabSnapshotCommandHandler : IRequestHandler<StoreCollabSnapshotCommand, Result>
{
    private readonly CollabStateLoader _states;
    private readonly IPageCollabWriteLock _lock;
    private readonly IDocumentDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _time;
    private readonly IAuditService _audit;

    public StoreCollabSnapshotCommandHandler(
        CollabStateLoader states,
        IPageCollabWriteLock collabLock,
        IDocumentDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider time,
        IAuditService audit)
    {
        _states = states;
        _lock = collabLock;
        _context = context;
        _requestContext = requestContext;
        _time = time;
        _audit = audit;
    }

    public async Task<Result> Handle(StoreCollabSnapshotCommand request, CancellationToken ct)
    {
        await _lock.AcquireAsync(request.PageId, ct);
        var state = await _states.FindAsync(request.PageId, track: true, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);
        if (state.Epoch != request.Epoch) return Result.Failure(CollabErrors.EpochMismatch);

        var isSeed = request.UpToSeq == 0;
        // The seed is first-writer-wins; a compaction may not go backwards or claim updates that do not exist.
        if (isSeed ? !state.NeedsSeed : request.UpToSeq < state.SnapshotSeq || request.UpToSeq > state.LastSeq)
            return Result.Failure(CollabErrors.SnapshotStale);

        var now = _time.UtcNow;
        long remainingBytes = 0;
        if (!isSeed)
        {
            // One statement per direction: drop what the snapshot covers, then weigh what is left.
            await _context.PageCollabUpdates
                .Where(u => u.PageId == request.PageId && u.Epoch == request.Epoch && u.Seq <= request.UpToSeq)
                .ExecuteDeleteAsync(ct);
            remainingBytes = await _context.PageCollabUpdates.AsNoTracking()
                .Where(u => u.PageId == request.PageId && u.Epoch == request.Epoch && u.Seq > request.UpToSeq)
                .SumAsync(u => (long)u.Update.Length, ct);
        }

        try
        {
            state.StoreSnapshot(request.Snapshot, request.UpToSeq, remainingBytes, now);
        }
        catch (Notrelix.Domain.Common.Exceptions.BusinessRuleException ex) when (ex.RuleCode == Notrelix.Domain.Documents.DocumentRuleCodes.Documents_Collab_StateTooLarge)
        {
            return Result.Failure(CollabErrors.TooLarge);
        }

        await _audit.RecordAsync(
            state.WorkspaceId, _requestContext.UserId, isSeed ? CollabAuditActions.SeedStored : CollabAuditActions.SnapshotStored,
            ResourceRef.Create(ResourceKind.Create("documents.page"), state.PageId),
            AuditMetadata.Create(), AuditSeverity.Info, cancellationToken: ct);
        return Result.Success();
    }
}
