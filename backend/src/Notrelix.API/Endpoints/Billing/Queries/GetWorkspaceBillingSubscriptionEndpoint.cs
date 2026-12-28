using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.GetWorkspaceBillingSubscription;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.PreviewSubscriptionEnd;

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

        group.MapWorkspaceGet("/subscription/end-preview", PreviewEndAsync)
            .WithName("Billing.Subscription.PreviewEnd")
            .WithTags("Billing")
            .WithSummary("Compare what the account uses now with the plan it falls back to when its paid plan ends; changes nothing")
            .Produces<SubscriptionEndPreviewDto>();
        return group;
    }

    private static async Task<IResult> PreviewEndAsync(Guid workspaceId, ISender sender) =>
        (await sender.Send(new PreviewSubscriptionEndQuery(workspaceId))).ToApiResult();

    private static async Task<IResult> HandleAsync(Guid workspaceId, ISender sender)
    {
        var result = await sender.Send(new GetWorkspaceBillingSubscriptionQuery(workspaceId));
        return result.ToApiResult();
    }
}
