using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.Application.Features.Documents.Collab.Queries.GetCollabSnapshot;

/// <summary>The stored compacted Yjs state of a live page, for the generation the caller names.</summary>
public record GetCollabSnapshotQuery(Guid PageId, int Epoch)
    : IQuery<Result<byte[]>>, IReadRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

public sealed class GetCollabSnapshotQueryValidator : AbstractValidator<GetCollabSnapshotQuery>
{
    public GetCollabSnapshotQueryValidator() => RuleFor(x => x.PageId).NotEmpty();
}

public sealed class GetCollabSnapshotQueryHandler : IRequestHandler<GetCollabSnapshotQuery, Result<byte[]>>
{
    private readonly CollabStateLoader _states;
    public GetCollabSnapshotQueryHandler(CollabStateLoader states) => _states = states;

    public async Task<Result<byte[]>> Handle(GetCollabSnapshotQuery request, CancellationToken ct)
    {
        var state = await _states.FindAsync(request.PageId, track: false, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);
        if (state.Epoch != request.Epoch) return Result<byte[]>.Failure(CollabErrors.EpochMismatch);
        return state.Snapshot is { } snapshot
            ? Result<byte[]>.Success(snapshot)
            : throw new NotFoundException(nameof(Page), request.PageId);
    }
}
