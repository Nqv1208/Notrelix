using Notrelix.API.Extensions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Rules.Queries.GetWorkspaceAutomations;

namespace Notrelix.API.Endpoints.Automation.Rules.Queries;

public static class ListAutomationRulesEndpoint
{
    public static IEndpointRouteBuilder MapListAutomationRules(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/", HandleAsync)
            .WithName("Automation.Rules.List")
            .WithTags("Automation.Rules")
            .WithSummary("Get workspace automation rules (deleted=true lists the rules deleted within the restore window)")
            .Produces<IReadOnlyList<AutomationRuleDto>>();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid workspaceId, ISender sender, Guid? boardId = null, bool deleted = false)
    {
        var result = await sender.Send(new GetWorkspaceAutomationsQuery(workspaceId, boardId, deleted));
        return result.ToApiResult();
    }
}
