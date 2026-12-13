using Notrelix.API.Contracts.Automation.Rules.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Automation.Switch;
using Notrelix.Application.Features.Automation.Switch.Commands.SetWorkspaceAutomationPaused;
using Notrelix.Application.Features.Automation.Switch.Queries.GetWorkspaceAutomationSwitch;

namespace Notrelix.API.Endpoints.Automation.Rules.Commands;

/// <summary>UC-AUT-N06: the workspace's pause-all switch, read and set by Owners and Admins (ManageAutomation).</summary>
public static class WorkspaceAutomationSwitchEndpoints
{
    public static IEndpointRouteBuilder MapWorkspaceAutomationSwitch(this IEndpointRouteBuilder group)
    {
        group.MapWorkspaceGet("/switch", GetAsync)
            .WithName("Automation.Switch.Get")
            .WithTags("Automation.Rules")
            .WithSummary("Whether all automation of the workspace is paused, with the version to quote when changing it")
            .Produces<WorkspaceAutomationSwitchDto>();

        group.MapWorkspacePost("/switch/pause", PauseAsync)
            .WithName("Automation.Switch.Pause")
            .WithTags("Automation.Rules")
            .WithSummary("Pause all automation of the workspace: no rule starts an execution until it is resumed; running ones finish")
            .Produces<WorkspaceAutomationSwitchDto>();

        group.MapWorkspacePost("/switch/resume", ResumeAsync)
            .WithName("Automation.Switch.Resume")
            .WithTags("Automation.Rules")
            .WithSummary("Resume the automation of the workspace")
            .Produces<WorkspaceAutomationSwitchDto>();
        return group;
    }

    private static async Task<IResult> GetAsync(Guid workspaceId, ISender sender)
        => (await sender.Send(new GetWorkspaceAutomationSwitchQuery(workspaceId))).ToApiResult();

    private static async Task<IResult> PauseAsync(Guid workspaceId, WorkspaceAutomationSwitchRequest body, ISender sender)
        => (await sender.Send(new SetWorkspaceAutomationPausedCommand(workspaceId, true, body.ExpectedVersion))).ToApiResult();

    private static async Task<IResult> ResumeAsync(Guid workspaceId, WorkspaceAutomationSwitchRequest body, ISender sender)
        => (await sender.Send(new SetWorkspaceAutomationPausedCommand(workspaceId, false, body.ExpectedVersion))).ToApiResult();
}
