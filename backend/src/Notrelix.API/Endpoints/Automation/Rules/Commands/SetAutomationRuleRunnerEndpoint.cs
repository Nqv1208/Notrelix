using Notrelix.API.Contracts.Automation.Rules.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Automation.Rules.Commands.SetAutomationRuleRunner;

namespace Notrelix.API.Endpoints.Automation.Rules.Commands;

public static class SetAutomationRuleRunnerEndpoint
{
    public static IEndpointRouteBuilder MapSetAutomationRuleRunner(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePut("/{automationId:guid}/runner", HandleAsync)
            .WithName("Automation.Rules.SetRunner")
            .WithTags("Automation.Rules")
            .WithSummary("Name the person an automation rule runs as; the change is a new rule version")
            .Produces(StatusCodes.Status204NoContent)
            .WithIdempotencyKey();
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid automationId,
        SetAutomationRuleRunnerRequest request,
        ISender sender)
    {
        if (request.ExpectedVersion is not { } expectedVersion)
            return EndpointExtensions.InvalidInput("expectedVersion is required.");

        var result = await sender.Send(new SetAutomationRuleRunnerCommand(automationId, request.RunnerUserId, expectedVersion, request.BoardId));
        return result.ToNoContentResult();
    }
}
