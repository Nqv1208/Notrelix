using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.Application.Features.Documents.Collab.Queries.ResolveCollabAccess;

/// <summary>
/// The collab mode one person has on a live page right now, asked on that person's behalf by the periodic
/// recheck of the collab server. The ViewPage gate is the canonical one; a person who fails it has no session.
/// </summary>
public record ResolveCollabAccessQuery(Guid PageId)
    : IQuery<Result<CollabAccess?>>, IReadRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewPage;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("documents.page"), PageId);
}

public sealed class ResolveCollabAccessQueryValidator : AbstractValidator<ResolveCollabAccessQuery>
{
    public ResolveCollabAccessQueryValidator() => RuleFor(x => x.PageId).NotEmpty();
}

public sealed class ResolveCollabAccessQueryHandler : IRequestHandler<ResolveCollabAccessQuery, Result<CollabAccess?>>
{
    private readonly CollabAccessResolver _access;
    public ResolveCollabAccessQueryHandler(CollabAccessResolver access) => _access = access;

    public async Task<Result<CollabAccess?>> Handle(ResolveCollabAccessQuery request, CancellationToken ct) =>
        Result<CollabAccess?>.Success(await _access.ResolveAsync(request.PageId, ct));
}
