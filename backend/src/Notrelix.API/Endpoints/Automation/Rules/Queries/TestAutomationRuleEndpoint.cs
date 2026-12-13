using Notrelix.API.Extensions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Rules.Queries.TestAutomationRule;

namespace Notrelix.API.Endpoints.Automation.Rules.Queries;

public static class TestAutomationRuleEndpoint
{
    public static IEndpointRouteBuilder MapTestAutomationRule(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/{automationId:guid}/test", HandleAsync)
            .WithName("Automation.Rules.Test")
            .WithTags("Automation.Rules")
            .WithSummary("Test-run an automation rule for a sample item: which steps would run, with nothing run and nothing written")
            .Produces<AutomationRuleTestDto>();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid automationId, ISender sender, Guid? itemId = null, Guid? boardId = null)
    {
        var result = await sender.Send(new TestAutomationRuleQuery(automationId, itemId, boardId));
        return result.ToApiResult();
    }
}
