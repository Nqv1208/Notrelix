using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.Application.Features.Documents.Collab.Queries.GetCollabUpdates;

/// <summary>The update batches of a live page after a sequence number, in order, for the generation the caller names.</summary>
public record GetCollabUpdatesQuery(Guid PageId, int Epoch, long AfterSeq)
    : IQuery<Result<CollabUpdatesDto>>, IReadRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

public sealed record CollabUpdatesDto(long LastSeq, IReadOnlyList<byte[]> Updates);

public sealed class GetCollabUpdatesQueryValidator : AbstractValidator<GetCollabUpdatesQuery>
{
    public GetCollabUpdatesQueryValidator()
    {
        RuleFor(x => x.PageId).NotEmpty();
        RuleFor(x => x.AfterSeq).GreaterThanOrEqualTo(0);
    }
}

public sealed class GetCollabUpdatesQueryHandler : IRequestHandler<GetCollabUpdatesQuery, Result<CollabUpdatesDto>>
{
    private readonly CollabStateLoader _states;
    private readonly IDocumentDbContext _context;

    public GetCollabUpdatesQueryHandler(CollabStateLoader states, IDocumentDbContext context)
    {
        _states = states;
        _context = context;
    }

    public async Task<Result<CollabUpdatesDto>> Handle(GetCollabUpdatesQuery request, CancellationToken ct)
    {
        var state = await _states.FindAsync(request.PageId, track: false, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);
        if (state.Epoch != request.Epoch) return Result<CollabUpdatesDto>.Failure(CollabErrors.EpochMismatch);

        var rows = await _context.PageCollabUpdates.AsNoTracking()
            .Where(u => u.PageId == request.PageId && u.Epoch == request.Epoch && u.Seq > request.AfterSeq)
            .OrderBy(u => u.Seq)
            .Select(u => new { u.Seq, u.Update })
            .ToListAsync(ct);
        return Result<CollabUpdatesDto>.Success(new CollabUpdatesDto(
            rows.Count == 0 ? state.LastSeq : rows[^1].Seq, rows.Select(r => r.Update).ToList()));
    }
}
