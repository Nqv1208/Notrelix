using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Application.Features.Billing.Subscriptions.Commands.CancelSubscription;
using Notrelix.Application.Features.Billing.Subscriptions.Commands.ResumeSubscription;

namespace Notrelix.API.Endpoints.Billing.Subscriptions;

public static class BillingSubscriptionChangeEndpoints
{
    public static IEndpointRouteBuilder MapBillingSubscriptionChanges(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/subscription/cancel", CancelAsync)
            .WithName("Billing.Subscription.Cancel")
            .WithTags("Billing")
            .WithSummary("Ask for the subscription to end when its period ends and return the operation to poll; it shows as ending when the provider reports it")
            .Produces<SubscriptionChangeDto>();

        group.MapWorkspacePost("/subscription/resume", ResumeAsync)
            .WithName("Billing.Subscription.Resume")
            .WithTags("Billing")
            .WithSummary("Take back a scheduled end of the subscription before its period is over and return the operation to poll")
            .Produces<SubscriptionChangeDto>();
        return group;
    }

    private static async Task<IResult> CancelAsync(Guid workspaceId, SubscriptionChangeBody body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CancelSubscriptionCommand(workspaceId, body.OperationId, body.ExpectedVersion), ct)).ToApiResult();

    private static async Task<IResult> ResumeAsync(Guid workspaceId, SubscriptionChangeBody body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ResumeSubscriptionCommand(workspaceId, body.OperationId, body.ExpectedVersion), ct)).ToApiResult();
}
