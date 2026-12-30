namespace Notrelix.Domain.Automation.Switch;

/// <summary>
/// The workspace's pause-all switch (UC-AUT-N06): while it is paused no rule of the workspace starts an execution. Rules keep
/// their own state and running executions finish. A workspace has no row until it is first paused; the row is kept after a
/// resume so its version keeps counting.
/// </summary>
public sealed class WorkspaceAutomationSwitch : AggregateRoot, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public bool IsPaused { get; private set; }

    /// <summary>When the current pause began; null while running.</summary>
    public DateTimeOffset? PausedAt { get; private set; }

    /// <summary>Who paused it; null while running.</summary>
    public Guid? PausedBy { get; private set; }

    private WorkspaceAutomationSwitch() : base() { }

    public static WorkspaceAutomationSwitch Pause(Guid accountId, Guid workspaceId, Guid pausedBy, DateTimeOffset at)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(pausedBy);

        var created = new WorkspaceAutomationSwitch
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            IsPaused = true,
            PausedAt = at,
            PausedBy = pausedBy,
        };
        created.SetAuditOnCreate(pausedBy, at);
        return created;
    }

    /// <summary>Pauses a running workspace. False (and no change) when it is already paused.</summary>
    public bool Pause(Guid pausedBy, DateTimeOffset at)
    {
        Guard.NotEmpty(pausedBy);
        if (IsPaused) return false;

        var pending = PrepareAuditUpdate(pausedBy, at);
        IsPaused = true;
        PausedAt = at;
        PausedBy = pausedBy;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        return true;
    }

    /// <summary>Resumes a paused workspace. False (and no change) when it is already running.</summary>
    public bool Resume(Guid resumedBy, DateTimeOffset at)
    {
        Guard.NotEmpty(resumedBy);
        if (!IsPaused) return false;

        var pending = PrepareAuditUpdate(resumedBy, at);
        IsPaused = false;
        PausedAt = null;
        PausedBy = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        return true;
    }
}
