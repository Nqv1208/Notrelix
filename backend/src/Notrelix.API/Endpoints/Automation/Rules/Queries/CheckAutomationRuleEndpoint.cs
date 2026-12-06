using Notrelix.API.Extensions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Rules.Queries.CheckAutomationRule;

namespace Notrelix.API.Endpoints.Automation.Rules.Queries;

public static class CheckAutomationRuleEndpoint
{
    public static IEndpointRouteBuilder MapCheckAutomationRule(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/{automationId:guid}/check", HandleAsync)
            .WithName("Automation.Rules.Check")
            .WithTags("Automation.Rules")
            .WithSummary("Check an automation rule before turning it on: what would refuse the enable, changing nothing")
            .Produces<AutomationRuleCheckDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid automationId, ISender sender, Guid? boardId = null)
    {
        var result = await sender.Send(new CheckAutomationRuleQuery(automationId, boardId));
        return result.ToApiResult();
    }
}
