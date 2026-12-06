using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Domain.Documents.Collab;

namespace Notrelix.Application.Features.Documents.Collab.Commands.AppendCollabUpdate;

/// <summary>
/// Appends one merged Yjs update batch to the log of a live page. Runs as the last contributor and needs the
/// UpdatePage decision for that person now. The server never reads the bytes; the batch is idempotent to apply,
/// so a retry that lands twice is harmless to the document. The sequence number is allocated under the page's
/// collab lock, so one page has one writer at a time.
/// </summary>
public record AppendCollabUpdateCommand(Guid PageId, int Epoch, byte[] Update, IReadOnlyList<Guid> Actors)
    : ICommand<Result<CollabAppendedDto>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public const int MaxActors = 64;

    public PermissionAction Action => PermissionAction.UpdatePage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

public sealed record CollabAppendedDto(long Seq);

public sealed class AppendCollabUpdateCommandValidator : AbstractValidator<AppendCollabUpdateCommand>
{
    public AppendCollabUpdateCommandValidator()
    {
        RuleFor(x => x.PageId).NotEmpty();
        RuleFor(x => x.Update).NotEmpty().Must(u => u.Length <= PageCollabState.MaxStateBytes);
        RuleFor(x => x.Actors).Must(a => a.Count is > 0 and <= AppendCollabUpdateCommand.MaxActors && a.All(id => id != Guid.Empty));
    }
}

public sealed class AppendCollabUpdateCommandHandler : IRequestHandler<AppendCollabUpdateCommand, Result<CollabAppendedDto>>
{
    private readonly CollabStateLoader _states;
    private readonly IPageCollabWriteLock _lock;
    private readonly IDocumentDbContext _context;
    private readonly IDateTimeProvider _time;

    public AppendCollabUpdateCommandHandler(
        CollabStateLoader states, IPageCollabWriteLock collabLock, IDocumentDbContext context, IDateTimeProvider time)
    {
        _states = states;
        _lock = collabLock;
        _context = context;
        _time = time;
    }

    public async Task<Result<CollabAppendedDto>> Handle(AppendCollabUpdateCommand request, CancellationToken ct)
    {
        await _lock.AcquireAsync(request.PageId, ct);
        var state = await _states.FindAsync(request.PageId, track: true, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);
        if (state.Epoch != request.Epoch) return Result<CollabAppendedDto>.Failure(CollabErrors.EpochMismatch);
        if (state.NeedsSeed) return Result<CollabAppendedDto>.Failure(CollabErrors.EpochMismatch);

        var now = _time.UtcNow;
        long seq;
        try
        {
            seq = state.AppendUpdate(request.Update.Length, now);
        }
        catch (Notrelix.Domain.Common.Exceptions.BusinessRuleException ex) when (ex.RuleCode == Notrelix.Domain.Documents.DocumentRuleCodes.Documents_Collab_StateTooLarge)
        {
            return Result<CollabAppendedDto>.Failure(CollabErrors.TooLarge);
        }

        _context.PageCollabUpdates.Add(PageCollabUpdate.Create(state, seq, request.Update, request.Actors, now));
        return Result<CollabAppendedDto>.Success(new CollabAppendedDto(seq));
    }
}
