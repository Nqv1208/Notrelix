namespace Notrelix.Application.Features.Automation.Switch;

/// <summary>The audit rows of the pause-all switch. They name the workspace and the new state only, in the same unit of work as the change.</summary>
public static class WorkspaceAutomationSwitchAudit
{
    public const string ResourceKindName = "automation.switch";
    public const string Paused = "AutomationWorkspacePaused";
    public const string Resumed = "AutomationWorkspaceResumed";

    public static Task RecordAsync(
        IAuditService audit, Guid workspaceId, Guid actorId, string action, bool paused, long version, CancellationToken cancellationToken) =>
        audit.RecordAsync(
            workspaceId,
            actorId,
            action,
            ResourceRef.Create(ResourceKind.Create(ResourceKindName), workspaceId, workspaceId),
            AuditMetadata.Create(),
            AuditSeverity.Info,
            cancellationToken: cancellationToken,
            change: new AuditChange(null, null, new { paused = !paused }, new { paused, version }));
}
