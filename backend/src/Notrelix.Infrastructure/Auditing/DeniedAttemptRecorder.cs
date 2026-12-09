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
            if (!_limiter.TryAcquire(attempt.WorkspaceId, attempt.ActorUserId, attempt.Action, out var suppressedSince))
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
                suppressedSince,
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
/// Bounds denial rows: one row per (workspace, actor, action) per window. Repeats inside the window are counted, and the
/// count is written into the next row for that key (suppressedSince), so a flood stays visible in the trail. Tracked
/// keys are capped per workspace, so one workspace cannot use up another's budget, and globally, so memory is bounded.
/// When a cap is reached the least recently recorded key is evicted and the new key is admitted: a new denial is never
/// dropped for lack of room. An evicted key's pending suppressed count is lost, which the caller cannot see.
/// </summary>
internal sealed class DeniedAttemptRateLimiter
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    public const int MaxKeysPerWorkspace = 200;
    public const int MaxTrackedKeys = 10_000;

    private sealed class Entry
    {
        public DateTimeOffset LastRecorded { get; set; }
        public int SuppressedSinceRecorded { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Func<DateTimeOffset> _now;
    private readonly int _perWorkspaceCap;
    private readonly int _globalCap;
    private readonly Dictionary<Guid, Dictionary<(Guid ActorId, string Action), Entry>> _byWorkspace = new();
    private int _tracked;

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

    internal int TrackedKeys => Volatile.Read(ref _tracked);

    internal int TrackedKeysIn(Guid workspaceId)
    {
        lock (_gate)
        {
            return _byWorkspace.TryGetValue(workspaceId, out var keys) ? keys.Count : 0;
        }
    }

    /// <summary>
    /// Decides whether this denial is written. <paramref name="suppressedSince"/> is the number of refused repeats of the
    /// same key since its last written row (zero when none).
    /// </summary>
    public bool TryAcquire(Guid workspaceId, Guid actorId, string action, out int suppressedSince)
    {
        var key = (actorId, action);
        var now = _now();
        lock (_gate)
        {
            if (!_byWorkspace.TryGetValue(workspaceId, out var keys))
            {
                keys = new Dictionary<(Guid ActorId, string Action), Entry>();
                _byWorkspace[workspaceId] = keys;
            }

            if (keys.TryGetValue(key, out var entry))
            {
                if (now - entry.LastRecorded < Window)
                {
                    entry.SuppressedSinceRecorded++;
                    suppressedSince = 0;
                    return false;
                }

                suppressedSince = entry.SuppressedSinceRecorded;
                entry.LastRecorded = now;
                entry.SuppressedSinceRecorded = 0;
                return true;
            }

            if (keys.Count >= _perWorkspaceCap)
            {
                EvictOldest(keys);
            }

            if (_tracked >= _globalCap)
            {
                EvictOldestGlobal();
            }

            keys[key] = new Entry { LastRecorded = now };
            _tracked++;
            suppressedSince = 0;
            return true;
        }
    }

    private void EvictOldest(Dictionary<(Guid ActorId, string Action), Entry> keys)
    {
        var oldest = keys.MinBy(pair => pair.Value.LastRecorded);
        keys.Remove(oldest.Key);
        _tracked--;
    }

    private void EvictOldestGlobal()
    {
        Guid? workspaceOfOldest = null;
        (Guid ActorId, string Action) keyOfOldest = default;
        var oldestAt = DateTimeOffset.MaxValue;
        foreach (var (workspaceId, keys) in _byWorkspace)
        {
            foreach (var pair in keys)
            {
                if (pair.Value.LastRecorded < oldestAt)
                {
                    oldestAt = pair.Value.LastRecorded;
                    workspaceOfOldest = workspaceId;
                    keyOfOldest = pair.Key;
                }
            }
        }

        if (workspaceOfOldest is { } workspace)
        {
            var keys = _byWorkspace[workspace];
            keys.Remove(keyOfOldest);
            _tracked--;
            if (keys.Count == 0)
            {
                _byWorkspace.Remove(workspace);
            }
        }
    }
}
