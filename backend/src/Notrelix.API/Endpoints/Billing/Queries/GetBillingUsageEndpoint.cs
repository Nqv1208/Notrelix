using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Usage.Queries.GetBillingUsage;

namespace Notrelix.API.Endpoints.Billing.Queries;

public static class GetBillingUsageEndpoint
{
    public static IEndpointRouteBuilder MapGetBillingUsage(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/usage", HandleAsync)
            .WithName("Billing.Usage.Get")
            .WithTags("Billing")
            .WithSummary("Get the account's automation runs of the current month, split over its workspaces")
            .Produces<BillingUsageDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid workspaceId, ISender sender)
    {
        var result = await sender.Send(new GetBillingUsageQuery(workspaceId));
        return result.ToApiResult();
    }
}
