using System.Text.Json;
using Notrelix.Application.Common.SystemOperations;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Audit;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// The retention sweep of the Board access-change log. A row is kept for <see cref="Retention"/> counted from when the
/// change occurred (90 days by default, the owner's rule); older rows are deleted oldest first in batches of
/// <see cref="BatchSize"/>, at most <see cref="MaxBatchesPerRun"/> batches per pass. Bound from
/// <c>Governance:AccessChanges:Retention</c> and validated on start. See <c>backend/docs/operations/configuration-and-runtime.md</c>.
/// </summary>
public sealed class ResourceAccessChangeRetentionOptions
{
    public const string SectionName = "Governance:AccessChanges:Retention";

    /// <summary>The owner's rule: a change is kept 90 days.</summary>
    public static readonly TimeSpan DefaultRetention = TimeSpan.FromDays(90);

    /// <summary>When false the sweep deletes nothing. Default true.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>How long a change is kept, counted from when it occurred. Default 90 days; never less than 30 days.</summary>
    public TimeSpan Retention { get; init; } = DefaultRetention;

    /// <summary>Time between passes. Default 1 hour.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Maximum rows deleted per transaction. Default 1000.</summary>
    public int BatchSize { get; init; } = 1000;

    /// <summary>Maximum batches per pass, so one pass never runs unbounded. Default 100 (100,000 rows at the default batch size).</summary>
    public int MaxBatchesPerRun { get; init; } = 100;

    /// <summary>The instant before which a change is deleted: <paramref name="now"/> minus <see cref="Retention"/>.</summary>
    public DateTimeOffset CutoffAt(DateTimeOffset now) => now - Retention;
}

public sealed class ResourceAccessChangeRetentionOptionsValidator : IValidateOptions<ResourceAccessChangeRetentionOptions>
{
    /// <summary>A shorter retention could delete changes the owner rule keeps; a zero or negative value would delete the whole log.</summary>
    public static readonly TimeSpan MinRetention = TimeSpan.FromDays(30);
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromDays(1);
    public const int MaxBatchSize = 10_000;
    public const int MaxBatchesPerRunLimit = 10_000;

    public ValidateOptionsResult Validate(string? name, ResourceAccessChangeRetentionOptions options)
    {
        var failures = new List<string>();
        var section = ResourceAccessChangeRetentionOptions.SectionName;

        if (options.Retention < MinRetention)
            failures.Add($"{section}:Retention must be at least {MinRetention}.");
        if (options.Interval < MinInterval || options.Interval > MaxInterval)
            failures.Add($"{section}:Interval must be between {MinInterval} and {MaxInterval}.");
        if (options.BatchSize is < 1 or > MaxBatchSize)
            failures.Add($"{section}:BatchSize must be between 1 and {MaxBatchSize}.");
        if (options.MaxBatchesPerRun is < 1 or > MaxBatchesPerRunLimit)
            failures.Add($"{section}:MaxBatchesPerRun must be between 1 and {MaxBatchesPerRunLimit}.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// One pass: deletes access-change rows older than the cutoff in bounded batches, then writes one summary audit entry
/// (count and cutoff date only) if the pass deleted anything. Each batch runs in its own transaction under the explicit
/// system (worker) tenant context with the RLS worker scope (no RLS bypass) and touches only
/// <c>governance.resource_access_changes</c>. Rows are claimed with <c>FOR UPDATE SKIP LOCKED</c>, so several API
/// instances can sweep at once. A cancelled pass rolls back its open batch and stops between batches.
/// </summary>
internal sealed class ResourceAccessChangeRetentionSweeper
{
    private static readonly SystemOperationReason SweepReason =
        new("Governance", "Delete Board access-change rows older than the retention period");

    private const string AuditAction = "AccessChangeLogPruned";
    private const string AuditResourceKind = "governance.access-change-log";

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IDateTimeProvider _clock;
    private readonly ResourceAccessChangeRetentionOptions _options;
    private readonly ILogger<ResourceAccessChangeRetentionSweeper> _logger;

    public ResourceAccessChangeRetentionSweeper(
        ApplicationDbContext context,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        IDateTimeProvider clock,
        IOptions<ResourceAccessChangeRetentionOptions> options,
        ILogger<ResourceAccessChangeRetentionSweeper> logger)
    {
        _context = context;
        _tenant = tenant;
        _rls = rls;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    /// <returns>The number of rows deleted.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var cutoff = _options.CutoffAt(_clock.UtcNow);
        var total = 0;
        var perWorkspace = new Dictionary<Guid, int>();

        for (var batches = 0; batches < _options.MaxBatchesPerRun && !cancellationToken.IsCancellationRequested; batches++)
        {
            var deleted = await DeleteBatchAsync(cutoff, cancellationToken);
            foreach (var workspaceId in deleted)
                perWorkspace[workspaceId] = perWorkspace.GetValueOrDefault(workspaceId) + 1;
            total += deleted.Count;
            if (deleted.Count < _options.BatchSize)
                break;
        }

        if (total > 0)
        {
            _logger.LogInformation("Access change retention removed {Count} rows older than {Cutoff}", total, cutoff);
            await RecordRunAsync(perWorkspace, cutoff, cancellationToken);
        }

        return total;
    }

    /// <returns>The workspace of every deleted row, so the pass can tell each workspace what was removed.</returns>
    private async Task<List<Guid>> DeleteBatchAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "resource-access-change-retention.sweep", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var batch = _options.BatchSize;
        var deleted = await _context.Database.SqlQuery<Guid>($"""
            DELETE FROM governance.resource_access_changes
            WHERE id IN (
                SELECT id
                FROM governance.resource_access_changes
                WHERE occurred_at < {cutoff}
                ORDER BY occurred_at
                LIMIT {batch}
                FOR UPDATE SKIP LOCKED)
            RETURNING workspace_id AS "Value"
            """).ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return deleted;
    }

    /// <summary>
    /// One entry per workspace that lost rows in the pass, in that workspace's own audit log so its Owner and Admin can
    /// read it, system actor. Its metadata is the count and the cutoff date; no row content. All entries are written in
    /// one short transaction after the batches. It runs without the caller's token so a stop request after deletes
    /// still records what was deleted.
    /// </summary>
    private async Task RecordRunAsync(IReadOnlyDictionary<Guid, int> perWorkspace, DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "resource-access-change-retention.audit", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(CancellationToken.None);
        await _rls.ApplyAsync(CancellationToken.None);

        var cutoffDate = cutoff.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (workspaceId, deleted) in perWorkspace)
        {
            var metadata = JsonSerializer.SerializeToDocument(new { rowsDeleted = deleted, cutoffDate });
            _context.EnterpriseAuditLogs.Add(new AuditLog(
                workspaceId, null, "System", AuditAction, AuditResourceKind, null, null, null,
                "Info", "Succeeded", null, null, null, null, null, null, null, metadata, _clock.UtcNow));
        }

        await _context.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);
    }
}

/// <summary>Hosted loop of <see cref="ResourceAccessChangeRetentionSweeper"/>; each pass runs in its own DI scope.</summary>
internal sealed class ResourceAccessChangeRetentionService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ResourceAccessChangeRetentionOptions _options;
    private readonly ILogger<ResourceAccessChangeRetentionService> _logger;

    public ResourceAccessChangeRetentionService(
        IServiceScopeFactory scopeFactory,
        IOptions<ResourceAccessChangeRetentionOptions> options,
        ILogger<ResourceAccessChangeRetentionService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("ResourceAccessChangeRetention is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<ResourceAccessChangeRetentionSweeper>();
                await sweeper.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "ResourceAccessChangeRetention pass failed");
            }

            try
            {
                await Task.Delay(_options.Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
