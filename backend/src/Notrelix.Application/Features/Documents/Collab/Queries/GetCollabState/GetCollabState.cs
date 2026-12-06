using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Collab.Services;
using Notrelix.Application.Features.Documents.Common;
using Notrelix.Application.Features.Documents.DTOs;

namespace Notrelix.Application.Features.Documents.Collab.Queries.GetCollabState;

/// <summary>
/// What the collab server needs to load a live page: the generation, the log counters, and, only while no shared
/// document exists yet, the block rows to seed it from. Gated like reading the page.
/// </summary>
public record GetCollabStateQuery(Guid PageId)
    : IQuery<Result<CollabStateDto>>, IReadRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

/// <param name="Seed">Set while the page has no stored shared document; the server builds one and stores it as the first snapshot.</param>
public sealed record CollabStateDto(
    int Epoch, long SnapshotSeq, long LastSeq, long LastProjectedSeq, bool HasSnapshot, CollabSeedDto? Seed);

public sealed record CollabSeedDto(IReadOnlyList<BlockDto> Blocks);

public sealed class GetCollabStateQueryValidator : AbstractValidator<GetCollabStateQuery>
{
    public GetCollabStateQueryValidator() => RuleFor(x => x.PageId).NotEmpty();
}

public sealed class GetCollabStateQueryHandler : IRequestHandler<GetCollabStateQuery, Result<CollabStateDto>>
{
    private readonly CollabStateLoader _states;
    private readonly IDocumentDbContext _context;

    public GetCollabStateQueryHandler(CollabStateLoader states, IDocumentDbContext context)
    {
        _states = states;
        _context = context;
    }

    public async Task<Result<CollabStateDto>> Handle(GetCollabStateQuery request, CancellationToken ct)
    {
        var state = await _states.FindAsync(request.PageId, track: false, ct)
            ?? throw new NotFoundException(nameof(Page), request.PageId);

        CollabSeedDto? seed = null;
        if (state.NeedsSeed)
        {
            var blocks = await _context.Blocks.AsNoTracking()
                .Where(b => b.PageId == request.PageId && b.DeletedAt == null)
                .ToListAsync(ct);
            // Fractional positions order by ordinal comparison, which the column collation does not guarantee.
            seed = new CollabSeedDto(blocks
                .OrderBy(b => b.Position.Value, StringComparer.Ordinal)
                .Select(DocumentDtoMapper.ToBlockDto)
                .ToList());
        }

        return Result<CollabStateDto>.Success(new CollabStateDto(
            state.Epoch, state.SnapshotSeq, state.LastSeq, state.LastProjectedSeq, state.Snapshot is not null, seed));
    }
}
