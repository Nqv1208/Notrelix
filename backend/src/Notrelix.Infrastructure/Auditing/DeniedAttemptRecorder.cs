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
            if (!_limiter.TryAcquire(attempt.WorkspaceId, attempt.ActorUserId, attempt.Action))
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
/// Bounds denial rows: one row per (workspace, actor, action) per window. A process-wide limit on tracked keys keeps
/// memory bounded under a flood from many actors; when the table is full and nothing has expired, a new key is not
/// recorded until an entry expires. The refusal itself is unaffected.
/// </summary>
internal sealed class DeniedAttemptRateLimiter
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    public const int MaxTrackedKeys = 10_000;

    private readonly Lock _gate = new();
    private readonly Dictionary<(Guid WorkspaceId, Guid ActorId, string Action), DateTimeOffset> _lastRecorded = new();

    public bool TryAcquire(Guid workspaceId, Guid actorId, string action)
    {
        var key = (workspaceId, actorId, action);
        var now = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            if (_lastRecorded.TryGetValue(key, out var last) && now - last < Window)
            {
                return false;
            }

            if (!_lastRecorded.ContainsKey(key) && _lastRecorded.Count >= MaxTrackedKeys)
            {
                foreach (var entry in _lastRecorded.Where(entry => now - entry.Value >= Window).ToList())
                {
                    _lastRecorded.Remove(entry.Key);
                }

                if (_lastRecorded.Count >= MaxTrackedKeys)
                {
                    return false;
                }
            }

            _lastRecorded[key] = now;
            return true;
        }
    }
}
