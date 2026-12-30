using Notrelix.Application.Common.SystemOperations;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Retention of captured reporting snapshots. Bound from <c>Analytics:Snapshots:Retention</c> and validated on start.
/// See <c>backend/docs/operations/configuration-and-runtime.md</c>. The operator override is this section: set
/// <c>Enabled</c> to false to keep every snapshot (a hold), or change <c>Retention</c> for an environment.
/// </summary>
public sealed class ReportingSnapshotRetentionOptions
{
    public const string SectionName = "Analytics:Snapshots:Retention";

    /// <summary>When false the sweep deletes nothing (the hold). Default true.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>How long a snapshot is kept, counted from when it was captured. Default 400 days.</summary>
    public TimeSpan Retention { get; init; } = TimeSpan.FromDays(400);

    /// <summary>Time between sweeps. Default 6 hours.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(6);

    /// <summary>Maximum rows deleted per transaction. Default 1000.</summary>
    public int BatchSize { get; init; } = 1000;
}

public sealed class ReportingSnapshotRetentionOptionsValidator : IValidateOptions<ReportingSnapshotRetentionOptions>
{
    // A typo must not wipe every snapshot, so the floor is a month.
    public static readonly TimeSpan MinRetention = TimeSpan.FromDays(30);
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromDays(1);
    public const int MaxBatchSize = 10_000;

    public ValidateOptionsResult Validate(string? name, ReportingSnapshotRetentionOptions options)
    {
        var failures = new List<string>();
        var section = ReportingSnapshotRetentionOptions.SectionName;

        if (options.Retention < MinRetention)
            failures.Add($"{section}:Retention must be at least {MinRetention}.");
        if (options.Interval < MinInterval || options.Interval > MaxInterval)
            failures.Add($"{section}:Interval must be between {MinInterval} and {MaxInterval}.");
        if (options.BatchSize is < 1 or > MaxBatchSize)
            failures.Add($"{section}:BatchSize must be between 1 and {MaxBatchSize}.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// One retention sweep: deletes snapshots captured before the retention cutoff, in bounded batches. Only
/// <c>reporting.reporting_snapshots</c> is touched: dashboards, projections and every source context keep their rows.
/// It runs under the explicit system (worker) tenant context with the RLS worker scope (no RLS bypass). Rows are claimed with <c>FOR UPDATE SKIP LOCKED</c>, so
/// several API instances can sweep at once without deleting a row twice or blocking each other.
///
/// <para>Tenant scope: the explicit system (worker) context, one table, no tenant content read. Batch bound:
/// <c>ReportingSnapshotRetentionOptions.BatchSize</c> rows per transaction. Occurrence identity: none is needed, because
/// the delete is idempotent and rows are claimed with SKIP LOCKED. Run record: one "pass finished" log entry with the
/// count, written even when it is zero.</para>
/// </summary>
internal sealed class ReportingSnapshotRetentionSweeper
{
    private static readonly SystemOperationReason SweepReason =
        new("Analytics", "Delete reporting snapshots older than the retention period");

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IDateTimeProvider _clock;
    private readonly ReportingSnapshotRetentionOptions _options;
    private readonly ILogger<ReportingSnapshotRetentionSweeper> _logger;

    public ReportingSnapshotRetentionSweeper(
        ApplicationDbContext context,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        IDateTimeProvider clock,
        IOptions<ReportingSnapshotRetentionOptions> options,
        ILogger<ReportingSnapshotRetentionSweeper> logger)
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
        var cutoff = _clock.UtcNow - _options.Retention;
        var total = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var deleted = await DeleteBatchAsync(cutoff, cancellationToken);
            total += deleted;
            if (deleted < _options.BatchSize)
                break;
        }

        _logger.LogInformation("Reporting snapshot retention pass finished: {Count} snapshots removed", total);

        return total;
    }

    private async Task<int> DeleteBatchAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "reporting-snapshot-retention.sweep", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var batch = _options.BatchSize;
        var deleted = await _context.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM reporting.reporting_snapshots
            WHERE id IN (
                SELECT id
                FROM reporting.reporting_snapshots
                WHERE captured_at < {cutoff}
                ORDER BY captured_at
                LIMIT {batch}
                FOR UPDATE SKIP LOCKED)
            """, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return deleted;
    }
}

/// <summary>Hosted loop of <see cref="ReportingSnapshotRetentionSweeper"/>; each pass runs in its own DI scope.</summary>
internal sealed class ReportingSnapshotRetentionService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ReportingSnapshotRetentionOptions _options;
    private readonly ILogger<ReportingSnapshotRetentionService> _logger;

    public ReportingSnapshotRetentionService(
        IServiceScopeFactory scopeFactory,
        IOptions<ReportingSnapshotRetentionOptions> options,
        ILogger<ReportingSnapshotRetentionService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("ReportingSnapshotRetention is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<ReportingSnapshotRetentionSweeper>();
                await sweeper.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "ReportingSnapshotRetention pass failed");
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
