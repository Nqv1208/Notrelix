using Notrelix.API.Extensions;
using Notrelix.Application.Features.Accounts.Accounts.Queries.ListMyAccounts;

namespace Notrelix.API.Endpoints.Accounts;

public static class ListMyAccountsEndpoint
{
    public static IEndpointRouteBuilder MapListMyAccounts(this IEndpointRouteBuilder group)
    {
        group.MapAuthenticatedGet("/", HandleAsync)
            .WithName("Accounts.ListMyAccounts")
            .WithTags("Accounts")
            .WithSummary("List the Accounts you are an active member of, with your role in each")
            .WithDescription("Only the caller's own active memberships, ordered by name, 50 a page (at most 100) with an offset cursor. An Account that is suspended or closed is listed with its status so it can be shown as unavailable.")
            .Produces<MyAccountPageDto>(StatusCodes.Status200OK, "application/json")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        return group;
    }

    private static async Task<IResult> HandleAsync(ISender sender, string? cursor, int? limit) =>
        (await sender.Send(new ListMyAccountsQuery(cursor, limit ?? ListMyAccountsQuery.DefaultLimit))).ToApiResult();
}
