using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Application.Features.Billing.Operations.Commands.OpenBillingPortal;
using Notrelix.Application.Features.Billing.Operations.Commands.StartBillingCheckout;
using Notrelix.Application.Features.Billing.Operations.Queries.GetBillingOperation;

namespace Notrelix.API.Endpoints.Billing.Operations;

public static class BillingOperationEndpoints
{
    public static IEndpointRouteBuilder MapBillingOperations(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/checkout", StartCheckoutAsync)
            .WithName("Billing.Checkout.Start")
            .WithTags("Billing")
            .WithSummary("Accept a checkout of a paid plan and return the operation to poll; the provider call runs later, outside the request")
            .Produces<BillingOperationDto>();

        group.MapWorkspacePost("/portal", OpenPortalAsync)
            .WithName("Billing.Portal.Open")
            .WithTags("Billing")
            .WithSummary("Accept the opening of the provider's billing portal and return the operation to poll")
            .Produces<BillingOperationDto>();

        group.MapWorkspaceGet("/operations/{operationId:guid}", GetAsync)
            .WithName("Billing.Operation.Get")
            .WithTags("Billing")
            .WithSummary("Read the state of a billing operation: pending, succeeded, failed or unknown")
            .Produces<BillingOperationDto>();
        return group;
    }

    private static async Task<IResult> StartCheckoutAsync(Guid workspaceId, StartBillingCheckoutBody body, ISender sender)
    {
        var result = await sender.Send(new StartBillingCheckoutCommand(workspaceId, body.OperationId, body.PlanCode));
        return result.ToApiResult();
    }

    private static async Task<IResult> OpenPortalAsync(Guid workspaceId, OpenBillingPortalBody body, ISender sender)
    {
        var result = await sender.Send(new OpenBillingPortalCommand(workspaceId, body.OperationId));
        return result.ToApiResult();
    }

    private static async Task<IResult> GetAsync(Guid workspaceId, Guid operationId, ISender sender)
    {
        var result = await sender.Send(new GetBillingOperationQuery(workspaceId, operationId));
        return result.ToApiResult();
    }
}
