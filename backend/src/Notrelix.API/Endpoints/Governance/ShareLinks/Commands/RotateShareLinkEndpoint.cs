using Notrelix.API.Extensions;
using Notrelix.Application.Features.Governance.ShareLinks.Commands.RotateShareLink;

namespace Notrelix.API.Endpoints.Governance.ShareLinks.Commands;

public static class RotateShareLinkEndpoint
{
    public static IEndpointRouteBuilder MapRotateShareLink(this IEndpointRouteBuilder group)
    {
        group.MapResourcePost("/{shareLinkId:guid}/rotate", HandleAsync)
            .WithName("Governance.ShareLinks.Rotate")
            .WithTags("Governance.ShareLinks")
            .WithSummary("Rotate a share link")
            .WithDescription("Authorized on the shared resource named by the route with the action that creating a link there needs. The old token stops working at once and answers the same NotFound as an unknown link; the new raw token is returned once and never again. A link that does not belong to that resource, is turned off or has expired answers NotFound. The expiry does not change.");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        string resourceType,
        Guid resourceId,
        Guid shareLinkId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RotateShareLinkCommand(resourceType, resourceId, shareLinkId),
            cancellationToken);
        return result.ToApiResult();
    }
}
