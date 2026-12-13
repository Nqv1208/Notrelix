using Notrelix.API.Extensions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Rules.Commands.RunAutomationRuleManually;

namespace Notrelix.API.Endpoints.Automation.Rules.Commands;

public static class RunAutomationRuleManuallyEndpoint
{
    public static IEndpointRouteBuilder MapRunAutomationRuleManually(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/{automationId:guid}/run/{itemId:guid}", HandleAsync)
            .WithName("Automation.Rules.RunManually")
            .WithTags("Automation.Rules")
            .WithSummary("Run a manual automation rule on an item as the person who pressed Run; the rule's runner is unchanged")
            .Produces<ManualAutomationRunDto>(StatusCodes.Status201Created)
            .WithIdempotencyKey();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid automationId, Guid itemId, ISender sender)
    {
        var result = await sender.Send(new RunAutomationRuleManuallyCommand(automationId, itemId));
        return result.ToCreatedResult($"/api/v1/automations/{automationId}/executions");
    }
}
