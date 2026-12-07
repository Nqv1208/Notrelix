using Notrelix.API.Extensions;
using Notrelix.Application.Features.Automation.Executions.Commands.RerunAutomationStep;

namespace Notrelix.API.Endpoints.Automation.Executions.Commands;

public static class RerunAutomationStepEndpoint
{
    public static IEndpointRouteBuilder MapRerunAutomationStep(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePost("/{automationId:guid}/executions/{executionId:guid}/steps/{stepIndex:int}/rerun", HandleAsync)
            .WithName("Automation.Executions.RerunStep")
            .WithTags("Automation.Executions")
            .WithSummary("Rerun the failed step of a failed automation execution as a new execution linked to it; the original is never changed")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithIdempotencyKey();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid automationId, Guid executionId, int stepIndex, ISender sender, Guid? boardId = null)
    {
        var result = await sender.Send(new RerunAutomationStepCommand(automationId, executionId, stepIndex, boardId));
        return result.ToCreatedResult($"/api/v1/automations/{automationId}/executions");
    }
}
