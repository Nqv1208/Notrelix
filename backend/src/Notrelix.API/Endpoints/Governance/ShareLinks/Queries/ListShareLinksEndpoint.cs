using Notrelix.API.Extensions;
using Notrelix.Application.Features.Governance.ShareLinks.Queries.ListShareLinks;

namespace Notrelix.API.Endpoints.Governance.ShareLinks.Queries;

public static class ListShareLinksEndpoint
{
    public static IEndpointRouteBuilder MapListShareLinks(this IEndpointRouteBuilder group)
    {
        group.MapResourceGet("/", HandleAsync)
            .WithName("Governance.ShareLinks.List")
            .WithTags("Governance.ShareLinks")
            .WithSummary("List the open share links of a resource")
            .WithDescription("Active, unexpired links only, newest first, authorized with the action that creates a link on the resource. The token and its digest are never returned.");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        string resourceType,
        Guid resourceId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListShareLinksQuery(resourceType, resourceId), cancellationToken);
        return result.ToApiResult();
    }
}
