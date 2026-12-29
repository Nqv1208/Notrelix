using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Plans.Queries.GetAccountPlanLabel;

namespace Notrelix.API.Endpoints.Billing.Queries;

public static class GetAccountPlanLabelEndpoint
{
    public static IEndpointRouteBuilder MapGetAccountPlanLabel(this IEndpointRouteBuilder group)
    {
        group.MapAccountGet("/plan-label", HandleAsync)
            .WithName("Billing.AccountPlanLabel.Get")
            .WithTags("Billing")
            .WithSummary("Get the name of the plan an Account is on, for an Account Owner or Admin")
            .WithDescription("The plan the Billing resolution gives the Account; no price, limit or subscription state. Any other member is refused.")
            .Produces<AccountPlanLabelDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return group;
    }

    private static async Task<IResult> HandleAsync(ISender sender) =>
        (await sender.Send(new GetAccountPlanLabelQuery())).ToApiResult();
}
