using System.Text.Json;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Audit;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Domain.Common.Auditing;
using Notrelix.Infrastructure.Identity.Services;

namespace Notrelix.Infrastructure.Auditing;

/// <summary>
/// Writes a denied-attempt row in its own transaction, scoped to the workspace of the refused request, on the
/// application role. The refused command's transaction is already doomed to roll back, so the row cannot share it.
/// The tenant and the DbContext are built here, not taken from the request scope, so the request's own tenant state
/// is never changed by the audit write.
/// </summary>
/// <remarks>
/// Never throws: any failure is logged as an error and the caller keeps its original refusal. Rate limiting happens
/// before any connection is opened, so a flood of identical denials costs no database work.
/// </remarks>
internal sealed class DeniedAttemptRecorder : IDeniedAttemptRecorder
{
    private readonly IServiceProvider _services;
    private readonly DeniedAttemptRateLimiter _limiter;
    private readonly ILogger<DeniedAttemptRecorder> _logger;

    public DeniedAttemptRecorder(
        IServiceProvider services,
        DeniedAttemptRateLimiter limiter,
        ILogger<DeniedAttemptRecorder> logger)
    {
        _services = services;
        _limiter = limiter;
        _logger = logger;
    }

    public async Task RecordAsync(DeniedAttempt attempt, CancellationToken cancellationToken)
    {
        try
        {
            var admission = _limiter.TryAcquire(attempt.WorkspaceId, attempt.ActorUserId, attempt.Action);
            if (!admission.Write)
            {
                return;
            }

            // Collaborators are resolved here, not in the constructor: a host that does not register one cannot
            // activate the recorder, and that must not fail the refused request. A missing one fails this write
            // alone, which is logged below.
            var options = _services.GetRequiredService<DbContextOptions<ApplicationDbContext>>();
            var rlsOptions = _services.GetRequiredService<IOptions<RlsOptions>>();
            var client = _services.GetService<IClientMetadata>();
            var execution = _services.GetService<IExecutionContextReader>();

            var tenant = new CurrentTenantContext();
            tenant.SetWorkspace(attempt.AccountId, attempt.WorkspaceId, attempt.ActorUserId);

            await using var db = new ApplicationDbContext(options, tenant);
            var rls = new RlsSessionContext(db, rlsOptions, tenant);

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await rls.ApplyAsync(cancellationToken);

            var metadata = JsonSerializer.SerializeToDocument(new
            {
                permission = attempt.Action,
                reason = attempt.DecisionCode ?? "Forbidden",
                suppressedSince = admission.SuppressedSince,
                overflowSince = admission.OverflowSince,
            });

            db.EnterpriseAuditLogs.Add(new AuditLog(
                workspaceId: attempt.WorkspaceId,
                actorUserId: attempt.ActorUserId,
                actorType: "User",
                action: DeniedAttempt.AuditActionName,
                resourceType: attempt.Resource?.Kind.Value,
                resourceId: attempt.Resource?.ResourceId,
                subjectType: null,
                subjectId: null,
                severity: AuditSeverity.Warning.ToString(),
                outcome: "Denied",
                ipAddress: client?.IpAddress,
                userAgent: client?.UserAgent,
                requestId: null,
                correlationId: execution?.CorrelationId.ToString(),
                causationId: execution?.CausationId?.ToString(),
                beforeJson: null,
                afterJson: null,
                metadataJson: metadata,
                occurredAt: DateTimeOffset.UtcNow));

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(
                exception,
                "Denied attempt audit row for {PermissionAction} could not be persisted; the refusal is returned unchanged",
                attempt.Action);
        }
    }
}

/// <summary>
/// Bounds denial rows: one row per (workspace, actor, action) per window. Repeats inside the window are counted and the
/// count is written into the next row for that key (suppressedSince). Only expired keys are ever removed. When a cap is
/// reached and no key has expired, the new key is refused and counted per workspace (overflowSince), which is written
/// into the next row of that workspace, so nothing is dropped silently and a rotating actor cannot buy a row per request.
/// Caps: per workspace (one workspace cannot exhaust another's budget) and global (bounded memory). Expired entries are
/// swept at most once per <see cref="SweepInterval"/>; a per-workspace prune runs when that workspace is at its cap.
/// An expired key's pending suppressed count is discarded with it when it is swept.
/// </summary>
internal sealed class DeniedAttemptRateLimiter
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(30);
    public const int MaxKeysPerWorkspace = 200;
    public const int MaxTrackedKeys = 10_000;

    /// <summary>
    /// Write: the row is written. SuppressedSince and OverflowSince are the counts to carry in it (zero when none).
    /// </summary>
    internal readonly record struct Admission(bool Write, int SuppressedSince, int OverflowSince);

    private sealed class Entry
    {
        public DateTimeOffset LastRecorded { get; set; }
        public int SuppressedSince { get; set; }
    }

    private sealed class WorkspaceState
    {
        public Dictionary<(Guid ActorId, string Action), Entry> Keys { get; } = new();
        public int Overflow { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Func<DateTimeOffset> _now;
    private readonly int _perWorkspaceCap;
    private readonly int _globalCap;
    private readonly Dictionary<Guid, WorkspaceState> _workspaces = new();
    private int _tracked;
    private DateTimeOffset _lastSweep = DateTimeOffset.MinValue;

    public DeniedAttemptRateLimiter()
        : this(() => DateTimeOffset.UtcNow, MaxKeysPerWorkspace, MaxTrackedKeys)
    {
    }

    internal DeniedAttemptRateLimiter(Func<DateTimeOffset> now, int perWorkspaceCap, int globalCap)
    {
        _now = now;
        _perWorkspaceCap = perWorkspaceCap;
        _globalCap = globalCap;
    }

    internal int TrackedKeys
    {
        get { lock (_gate) return _tracked; }
    }

    /// <summary>Recounts the entries from the tables; tests compare it with <see cref="TrackedKeys"/>.</summary>
    internal int RecountedKeys
    {
        get { lock (_gate) return _workspaces.Values.Sum(state => state.Keys.Count); }
    }

    internal int TrackedKeysIn(Guid workspaceId)
    {
        lock (_gate)
        {
            return _workspaces.TryGetValue(workspaceId, out var state) ? state.Keys.Count : 0;
        }
    }

    internal int OverflowPending(Guid workspaceId)
    {
        lock (_gate)
        {
            return _workspaces.TryGetValue(workspaceId, out var state) ? state.Overflow : 0;
        }
    }

    public Admission TryAcquire(Guid workspaceId, Guid actorId, string action)
    {
        var key = (actorId, action);
        lock (_gate)
        {
            var now = _now();

            if (_workspaces.TryGetValue(workspaceId, out var known) && known.Keys.TryGetValue(key, out var entry))
            {
                if (now - entry.LastRecorded < Window)
                {
                    entry.SuppressedSince++;
                    return new Admission(false, 0, 0);
                }

                var suppressed = entry.SuppressedSince;
                entry.LastRecorded = now;
                entry.SuppressedSince = 0;
                return Written(known, suppressed);
            }

            // A new key: make room only by removing expired entries, and only then look the workspace up again, since a
            // sweep may remove an empty workspace table.
            if (StateFor(workspaceId).Keys.Count >= _perWorkspaceCap)
            {
                PruneExpired(StateFor(workspaceId), now);
            }

            if (_tracked >= _globalCap && now - _lastSweep >= SweepInterval)
            {
                Sweep(now);
            }

            var state = StateFor(workspaceId);
            if (state.Keys.Count >= _perWorkspaceCap || _tracked >= _globalCap)
            {
                if (state.Overflow < int.MaxValue)
                {
                    state.Overflow++;
                }

                return new Admission(false, 0, 0);
            }

            state.Keys[key] = new Entry { LastRecorded = now };
            _tracked++;
            return Written(state, 0);
        }
    }

    private WorkspaceState StateFor(Guid workspaceId)
    {
        if (!_workspaces.TryGetValue(workspaceId, out var state))
        {
            state = new WorkspaceState();
            _workspaces[workspaceId] = state;
        }

        return state;
    }

    private Admission Written(WorkspaceState state, int suppressed)
    {
        var overflow = state.Overflow;
        state.Overflow = 0;
        return new Admission(true, suppressed, overflow);
    }

    private void PruneExpired(WorkspaceState state, DateTimeOffset now)
    {
        var expired = state.Keys.Where(pair => now - pair.Value.LastRecorded >= Window).Select(pair => pair.Key).ToArray();
        foreach (var key in expired)
        {
            state.Keys.Remove(key);
            _tracked--;
        }
    }

    private void Sweep(DateTimeOffset now)
    {
        _lastSweep = now;
        foreach (var workspaceId in _workspaces.Keys.ToArray())
        {
            var state = _workspaces[workspaceId];
            PruneExpired(state, now);
            if (state.Keys.Count == 0 && state.Overflow == 0)
            {
                _workspaces.Remove(workspaceId);
            }
        }
    }
}
