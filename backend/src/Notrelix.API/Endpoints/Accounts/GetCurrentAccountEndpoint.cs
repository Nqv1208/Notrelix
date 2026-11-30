using Notrelix.API.Extensions;
using Notrelix.Application.Features.Accounts.Accounts.Queries.GetCurrentAccount;

namespace Notrelix.API.Endpoints.Accounts;

public static class GetCurrentAccountEndpoint
{
    public static IEndpointRouteBuilder MapGetCurrentAccount(this IEndpointRouteBuilder group)
    {
        group.MapAccountGet("/current", HandleAsync)
            .WithName("Accounts.GetCurrentAccount")
            .WithTags("Accounts")
            .WithSummary("Read the current account, the caller's account role and its workspace and people counts")
            .Produces<CurrentAccountDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(ISender sender) =>
        (await sender.Send(new GetCurrentAccountQuery())).ToApiResult();
}
