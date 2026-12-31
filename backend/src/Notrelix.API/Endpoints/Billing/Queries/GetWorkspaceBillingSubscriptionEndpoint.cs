using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.GetWorkspaceBillingSubscription;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.ListBillingManagers;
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

        group.MapWorkspaceGet("/managers", ManagersAsync)
            .WithName("Billing.Managers.List")
            .WithTags("Billing")
            .WithSummary("List who manages billing from this workspace, for a person to ask; not for Guests")
            .Produces<IReadOnlyList<BillingManagerDto>>()
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapWorkspaceGet("/subscription/end-preview", PreviewEndAsync)
            .WithName("Billing.Subscription.PreviewEnd")
            .WithTags("Billing")
            .WithSummary("Compare what the account uses now with the plan it falls back to when its paid plan ends, or with the lower plan named; changes nothing")
            .Produces<SubscriptionEndPreviewDto>();
        return group;
    }

    private static async Task<IResult> ManagersAsync(Guid workspaceId, ISender sender) =>
        (await sender.Send(new ListBillingManagersQuery(workspaceId))).ToApiResult();

    private static async Task<IResult> PreviewEndAsync(Guid workspaceId, string? planCode, ISender sender) =>
        (await sender.Send(new PreviewSubscriptionEndQuery(workspaceId, planCode))).ToApiResult();

    private static async Task<IResult> HandleAsync(Guid workspaceId, ISender sender)
    {
        var result = await sender.Send(new GetWorkspaceBillingSubscriptionQuery(workspaceId));
        return result.ToApiResult();
    }
}
