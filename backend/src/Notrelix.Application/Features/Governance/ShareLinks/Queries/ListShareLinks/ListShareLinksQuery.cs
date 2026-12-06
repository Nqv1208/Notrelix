using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Governance.DTOs;

namespace Notrelix.Application.Features.Governance.ShareLinks.Queries.ListShareLinks;

/// <summary>
/// The links of one resource that still open it (Active and unexpired), newest first, for its Share dialog. The same
/// action that makes or turns off a link there decides who sees the list, so a person who may not share the
/// resource gets the pipeline's answer, not an empty list. Never the token or its digest (Lead decision L6).
/// </summary>
public record ListShareLinksQuery(string ResourceKind, Guid ResourceId)
    : IQuery<Result<List<ShareLinkDto>>>, IAuthenticatedRequest, IReadRequest, IResourceScopedRequest, IRequirePermission
{
    internal ResourceKind Kind => ShareLinkResources.ParseKind(ResourceKind);

    PermissionAction IRequirePermission.Action => ShareLinkResources.ActionFor(Kind);
    ResourceRef IResourceScopedRequest.Resource => ResourceRef.Create(Kind, ResourceId);
    ResourceRef IRequirePermission.Resource => ResourceRef.Create(Kind, ResourceId);
}

public sealed class ListShareLinksQueryValidator : AbstractValidator<ListShareLinksQuery>
{
    public ListShareLinksQueryValidator()
    {
        RuleFor(x => x.ResourceKind)
            .Must(kind => ResourceKind.TryCreate(kind, out _))
            .WithMessage("'ResourceKind' must be a canonical resource kind (context.resource), e.g. 'documents.page'.");
    }
}

public class ListShareLinksQueryHandler : IRequestHandler<ListShareLinksQuery, Result<List<ShareLinkDto>>>
{
    private readonly IGovernanceDbContext _context;
    private readonly IDateTimeProvider _clock;

    public ListShareLinksQueryHandler(IGovernanceDbContext context, IDateTimeProvider clock)
    {
        _context = context;
        _clock = clock;
    }

    public async Task<Result<List<ShareLinkDto>>> Handle(ListShareLinksQuery request, CancellationToken cancellationToken)
    {
        var kind = request.Kind;
        var now = _clock.UtcNow;
        var links = await _context.ShareLinks.AsNoTracking()
            .Where(l => l.ResourceKind == kind && l.ResourceId == request.ResourceId
                        && l.Status == ShareLinkStatus.Active && (l.ExpiresAt == null || l.ExpiresAt > now))
            .OrderByDescending(l => l.CreatedAt)
            .Take(50)
            .ToListAsync(cancellationToken);

        return Result<List<ShareLinkDto>>.Success(links.Select(l => new ShareLinkDto(
            l.Id, l.WorkspaceId, l.ResourceKind.ToString(), l.ResourceId, l.AccessMode.ToString(), l.Level.ToString(),
            true, l.ExpiresAt, l.CreatedAt)).ToList());
    }
}
