namespace Notrelix.API.Contracts.Automation.Rules.Requests;

/// <summary>ExpectedVersion is the switch version the caller read (0 when the workspace was never paused); a stale one is refused with 412.</summary>
public record WorkspaceAutomationSwitchRequest(long ExpectedVersion);
