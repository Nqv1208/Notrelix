using Notrelix.API.Extensions;
using Notrelix.Application.Features.WorkManagement.BoardItems.Queries.ListPageLinkedItems;

namespace Notrelix.API.Endpoints.WorkManagement.BoardItems.Queries;

public static class ListPageLinkedItemsEndpoint
{
    public static IEndpointRouteBuilder MapListPageLinkedItems(this IEndpointRouteBuilder group)
    {
        group.MapResourceGet("/linked-items", HandleAsync)
            .WithName("WorkManagement.BoardItems.ListPageLinkedItems")
            .WithTags("WorkManagement.BoardItems")
            .WithSummary("List the board items linked to a Documents page that the caller may open")
            .WithDescription("Items the caller cannot see, or that were deleted, are not named; they are counted in hiddenCount.")
            .Produces<PageLinkedItemListDto>(StatusCodes.Status200OK, "application/json");
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid pageId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListPageLinkedItemsQuery(pageId), cancellationToken);
        return result.ToApiResult();
    }
}
