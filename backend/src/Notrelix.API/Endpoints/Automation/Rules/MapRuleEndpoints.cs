using Notrelix.API.Endpoints.Automation.Executions.Commands;
using Notrelix.API.Endpoints.Automation.Rules.Commands;
using Notrelix.API.Endpoints.Automation.Rules.Queries;

namespace Notrelix.API.Endpoints.Automation.Rules;

public static class MapRuleEndpoints
{
    public static IEndpointRouteBuilder MapRulesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/api/v1/workspaces/{workspaceId:guid}/automations")
            .WithTags("Automation.Rules")
            .WithOpenApi();

        group.MapListAutomationRules();
        group.MapCreateAutomationRule();
        group.MapSetAutomationRuleEnabled();
        group.MapUpdateAutomationRule();
        group.MapDeleteAutomationRule();
        group.MapCancelAutomationExecution();
        group.MapRerunAutomationStep();
        group.MapRestoreAutomationRule();
        group.MapSetAutomationRuleRunner();
        group.MapCheckAutomationRule();
        group.MapTestAutomationRule();
        group.MapWorkspaceAutomationSwitch();
        group.MapRunAutomationRuleManually();
        group.MapGetManualAutomations();

        return app;
    }
}
