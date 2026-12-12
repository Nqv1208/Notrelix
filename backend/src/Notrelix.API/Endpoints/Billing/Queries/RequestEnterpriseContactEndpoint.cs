using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Sales.Commands.RequestEnterpriseContact;

namespace Notrelix.API.Endpoints.Billing.Queries;

public static class RequestEnterpriseContactEndpoint
{
    public static IEndpointRouteBuilder MapRequestEnterpriseContact(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/contact-sales", HandleAsync)
            .WithIdempotencyKey()
            .WithName("Billing.ContactSales.Request")
            .WithTags("Billing")
            .WithSummary("Ask sales to contact the account about the contract-priced plan; an open request answers a repeat")
            .Produces<SalesRequestDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid workspaceId, ISender sender)
    {
        var result = await sender.Send(new RequestEnterpriseContactCommand(workspaceId));
        return result.ToApiResult();
    }
}
