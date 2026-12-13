namespace Notrelix.Infrastructure.Observability;

/// <summary>How the startup role guard ended. A guard that fails in Enforce mode stops the host, so no outcome is recorded for it.</summary>
public enum RoleGuardOutcome
{
    Pending,

    /// <summary>The application, background and operator logins were read back from the database and are constrained by RLS.</summary>
    Verified,

    /// <summary>The guard was switched off (<c>Rls:RoleEnforcement=Off</c>) or the provider has no roles to check.</summary>
    Skipped,

    /// <summary>The guard found violations and <c>Warn</c> mode let the host go on; the warning is in the log.</summary>
    Warned,
}

/// <summary>
/// What the startup probe (<c>GET /health/startup</c>, UC-PLT-N06) reports: the process has finished starting. Option
/// validation runs while the host builds, so once the application has started it has passed. The role guard is a hosted
/// service, so it must also have finished. Until both hold the probe answers 503 and an orchestrator keeps the slow
/// start from being killed by the liveness probe.
/// </summary>
public sealed class StartupProgress
{
    private int _roleGuard;
    private volatile bool _applicationStarted;

    // Optional so hostless service collections (runtime-chain integration tests) can still build the role guard; without a host the probe stays "starting".
    public StartupProgress(IHostApplicationLifetime? lifetime = null)
    {
        lifetime?.ApplicationStarted.Register(() => _applicationStarted = true);
    }

    public RoleGuardOutcome RoleGuard => (RoleGuardOutcome)Volatile.Read(ref _roleGuard);

    public bool IsStarted => _applicationStarted && RoleGuard != RoleGuardOutcome.Pending;

    public void RoleGuardFinished(RoleGuardOutcome outcome) => Volatile.Write(ref _roleGuard, (int)outcome);
}
