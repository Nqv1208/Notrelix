using Notrelix.API.Contracts.Automation.Rules.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Automation.Rules.Commands.UpdateAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.API.Endpoints.Automation.Rules.Commands;

public static class UpdateAutomationRuleEndpoint
{
    public static IEndpointRouteBuilder MapUpdateAutomationRule(this IEndpointRouteBuilder group)
    {
        group.MapWorkspacePut("/{automationId:guid}", HandleAsync)
            .WithName("Automation.Rules.Update")
            .WithTags("Automation.Rules")
            .WithSummary("Edit an automation rule (creates a new version)")
            .WithDescription("Pass the version you read as expectedVersion; answers 412 when it is stale. A save that changes nothing creates no version.")
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status412PreconditionFailed)
            .WithIdempotencyKey();
        return group;
    }

    private static async Task<IResult> HandleAsync(
        Guid automationId,
        UpdateAutomationRuleRequest request,
        ISender sender)
    {
        if (request.ExpectedVersion is not { } expectedVersion)
            return EndpointExtensions.InvalidInput("expectedVersion is required.");

        var result = await sender.Send(new UpdateAutomationRuleCommand(
            automationId,
            request.Name,
            request.TriggerEvent,
            request.TriggerConfiguration,
            request.Actions.Select(a => new RuleActionInput(a.Type, a.Configuration)).ToList(),
            expectedVersion,
            request.Conditions,
            request.BoardId));
        return result.ToNoContentResult();
    }
}
