using Notrelix.API.Extensions;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Rules.Queries.GetManualAutomations;

namespace Notrelix.API.Endpoints.Automation.Rules.Queries;

public static class GetManualAutomationsEndpoint
{
    public static IEndpointRouteBuilder MapGetManualAutomations(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/manual/{itemId:guid}", HandleAsync)
            .WithName("Automation.Rules.ListManual")
            .WithTags("Automation.Rules")
            .WithSummary("List the active manual rules a person can run on an item (id and name only)")
            .Produces<IReadOnlyList<ManualAutomationRuleDto>>();
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid itemId, Guid boardId, ISender sender)
    {
        var result = await sender.Send(new GetManualAutomationsQuery(boardId, itemId));
        return result.ToApiResult();
    }
}
