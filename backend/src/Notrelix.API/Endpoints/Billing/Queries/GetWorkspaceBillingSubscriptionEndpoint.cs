using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.GetWorkspaceBillingSubscription;

namespace Notrelix.API.Endpoints.Billing.Queries;

public static class GetWorkspaceBillingSubscriptionEndpoint
{
    public static IEndpointRouteBuilder MapGetWorkspaceBillingSubscription(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/subscription", HandleAsync)
            .WithName("Billing.Subscription.Get")
            .WithTags("Billing")
            .WithSummary("Get the subscription of the workspace's account: plan, status, period, next change and the trials it may start")
            .Produces<BillingSubscriptionOverviewDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid workspaceId, ISender sender)
    {
        var result = await sender.Send(new GetWorkspaceBillingSubscriptionQuery(workspaceId));
        return result.ToApiResult();
    }
}
