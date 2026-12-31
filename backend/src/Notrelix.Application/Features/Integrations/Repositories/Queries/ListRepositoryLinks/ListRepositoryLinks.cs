using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Integrations.Abstractions;

namespace Notrelix.Application.Features.Integrations.Repositories.Queries.ListRepositoryLinks;

public record ListRepositoryLinksQuery(Guid WorkspaceId)
    : IQuery<Result<IReadOnlyList<RepositoryLinkDto>>>, IReadRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageIntegrations;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed class ListRepositoryLinksQueryHandler(IIntegrationDbContext context)
    : IRequestHandler<ListRepositoryLinksQuery, Result<IReadOnlyList<RepositoryLinkDto>>>
{
    private const int MaxLinks = 50;

    public async Task<Result<IReadOnlyList<RepositoryLinkDto>>> Handle(
        ListRepositoryLinksQuery request, CancellationToken cancellationToken)
    {
        var links = await context.RepositoryLinks.AsNoTracking()
            .Where(l => l.WorkspaceId == request.WorkspaceId && l.DeletedAt == null)
            .OrderBy(l => l.Repository).Take(MaxLinks).ToListAsync(cancellationToken);
        var live = await context.IntegrationConnections.AsNoTracking()
            .Where(c => c.WorkspaceId == request.WorkspaceId && c.DeletedAt == null
                && (c.Status == IntegrationConnectionStatus.Active || c.Status == IntegrationConnectionStatus.Error))
            .Select(c => c.Id).ToListAsync(cancellationToken);
        return Result<IReadOnlyList<RepositoryLinkDto>>.Success(links.Select(l => RepositoryLinkMapper.ToDto(l, live.Contains(l.ConnectionId))).ToList());
    }
}
