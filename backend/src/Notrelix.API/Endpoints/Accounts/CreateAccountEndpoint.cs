using Notrelix.API.Contracts.Accounts.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Accounts.Accounts.Commands.CreateAccount;
using Notrelix.Application.Features.Accounts.Accounts.Queries.ListMyAccounts;

namespace Notrelix.API.Endpoints.Accounts;

public static class CreateAccountEndpoint
{
    public static IEndpointRouteBuilder MapCreateAccount(this IEndpointRouteBuilder group)
    {
        group.MapAuthenticatedPost("/", HandleAsync)
            .WithIdempotencyKey()
            .WithName("Accounts.CreateAccount")
            .WithTags("Accounts")
            .WithSummary("Create an additional Team Account; the caller becomes its only Owner")
            .WithDescription("Needs a confirmed email. At most 10 owned Accounts per person (409 accounts.account.limit-reached). A slug already taken answers 409 accounts.account.slug-taken and names only the slug; a slug left out is made from the name. A retry under the same Idempotency-Key returns the first Account.")
            .Produces<MyAccountDto>(StatusCodes.Status201Created, "application/json")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return group;
    }

    private static async Task<IResult> HandleAsync(CreateAccountRequest body, ISender sender) =>
        (await sender.Send(new CreateAccountCommand(body.Name, body.Slug, body.LegalName))).ToCreatedResult();
}
