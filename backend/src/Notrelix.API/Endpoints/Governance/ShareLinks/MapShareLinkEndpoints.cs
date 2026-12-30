using Notrelix.API.Endpoints.Governance.ShareLinks.Commands;
using Notrelix.API.Endpoints.Governance.ShareLinks.Queries;

namespace Notrelix.API.Endpoints.Governance.ShareLinks;

public static class MapShareLinkEndpoints
{
    public static IEndpointRouteBuilder MapShareLinksEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/api/v1/resources/{resourceType}/{resourceId:guid}/share-links")
            .WithTags("Governance.ShareLinks")
            .WithOpenApi();

        group.MapCreateShareLink();
        group.MapListShareLinks();
        group.MapDisableShareLink();
        group.MapRotateShareLink();

        return app;
    }
}
