namespace Notrelix.Application.Features.Automation.Ports;

/// <summary>
/// Automation's save-time check of a Slack action's connection: the connection is in the rule's workspace, Active, a Slack
/// connection, and its grant carries chat:write. Null when usable, otherwise the stable rule code of the refusal
/// (<c>Automation_Action_SlackConnection*</c>), so a form can tell which one it was.
/// </summary>
public interface IAutomationSlackConnectionCheck
{
    Task<string?> CheckUsableAsync(Guid workspaceId, Guid connectionId, CancellationToken cancellationToken);
}
