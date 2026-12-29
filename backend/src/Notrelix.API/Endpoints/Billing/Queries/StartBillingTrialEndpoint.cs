using Notrelix.API.Extensions;
using Notrelix.Application.Features.Billing.Trials.Commands.StartBillingTrial;

namespace Notrelix.API.Endpoints.Billing.Queries;

public static class StartBillingTrialEndpoint
{
    public static IEndpointRouteBuilder MapStartBillingTrial(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/trial", HandleAsync)
            .WithIdempotencyKey()
            .WithName("Billing.Trial.Start")
            .WithTags("Billing")
            .WithSummary("Start the 14-day trial of a paid plan for the account; a repeat returns the running trial")
            .Produces<BillingTrialDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid workspaceId, StartBillingTrialBody body, ISender sender)
    {
        var result = await sender.Send(new StartBillingTrialCommand(workspaceId, body.PlanCode));
        return result.ToApiResult();
    }
}
