namespace Notrelix.Application.Features.Automation.Switch;

/// <summary>
/// The pause-all switch of a workspace (UC-AUT-N06). <see cref="Version"/> is 0 until the workspace was first paused; a caller
/// quotes the version it read when it pauses or resumes.
/// </summary>
public sealed record WorkspaceAutomationSwitchDto(bool Paused, long Version, DateTimeOffset? PausedAt, Guid? PausedBy)
{
    public static WorkspaceAutomationSwitchDto From(WorkspaceAutomationSwitch? row) =>
        row is null ? new(false, 0, null, null) : new(row.IsPaused, row.Version, row.PausedAt, row.PausedBy);
}
