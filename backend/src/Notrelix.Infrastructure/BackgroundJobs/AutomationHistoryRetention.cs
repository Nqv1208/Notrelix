using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Automation.Executions.Queries.GetAutomationExecutions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// UC-AUT-J04: retention of the automation run history. A finished run of a live rule is kept 400 days, then purged;
/// a run of a deleted rule goes once the rule has been deleted for longer than the 90 days its history stays readable
/// (<see cref="GetAutomationExecutionsQueryHandler.DeletedRuleRetention"/>). A run that is Queued or Running is never
/// touched. Bound from <c>Automation:History:Retention</c> and validated on start.
/// </summary>
public sealed class AutomationHistoryRetentionOptions
{
    public const string SectionName = "Automation:History:Retention";

    /// <summary>When false the sweep deletes nothing. Default true.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>How long the finished runs of a live rule are kept, counted from when they finished. Default 400 days.</summary>
    public TimeSpan Retention { get; init; } = TimeSpan.FromDays(400);

    /// <summary>Time between sweeps. Default 1 hour.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Maximum runs deleted per transaction. Default 1000.</summary>
    public int BatchSize { get; init; } = 1000;
}

public sealed class AutomationHistoryRetentionOptionsValidator : IValidateOptions<AutomationHistoryRetentionOptions>
{
    public static readonly TimeSpan MinRetention = TimeSpan.FromDays(91);
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromDays(1);
    public const int MaxBatchSize = 10_000;

    public ValidateOptionsResult Validate(string? name, AutomationHistoryRetentionOptions options)
    {
        var failures = new List<string>();
        var section = AutomationHistoryRetentionOptions.SectionName;

        // A live rule's history must outlast the 90 days a deleted rule's stays readable.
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
/// One retention sweep: deletes finished runs (and their steps) past the retention in bounded batches, under the
/// explicit system (worker) tenant context with the RLS worker scope (no RLS bypass). Rows are claimed with
/// <c>FOR UPDATE SKIP LOCKED</c>, so several API instances can sweep at once without deleting a run twice, and a run that
/// is still Queued or Running is never selected, so a purge cannot cut one short.
/// </summary>
internal sealed class AutomationHistoryRetentionSweeper
{
    private static readonly SystemOperationReason SweepReason =
        new("Automation", "Delete finished automation runs past the history retention");

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IDateTimeProvider _clock;
    private readonly AutomationHistoryRetentionOptions _options;
    private readonly ILogger<AutomationHistoryRetentionSweeper> _logger;

    public AutomationHistoryRetentionSweeper(
        ApplicationDbContext context,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        IDateTimeProvider clock,
        IOptions<AutomationHistoryRetentionOptions> options,
        ILogger<AutomationHistoryRetentionSweeper> logger)
    {
        _context = context;
        _tenant = tenant;
        _rls = rls;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    /// <returns>The number of runs deleted.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var liveCutoff = now - _options.Retention;
        var deletedRuleCutoff = now - GetAutomationExecutionsQueryHandler.DeletedRuleRetention;
        var total = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var deleted = await DeleteBatchAsync(liveCutoff, deletedRuleCutoff, cancellationToken);
            total += deleted;
            if (deleted < _options.BatchSize)
                break;
        }

        if (total > 0)
        {
            _logger.LogInformation("Automation history retention removed {Count} runs", total);
        }

        return total;
    }

    private async Task<int> DeleteBatchAsync(DateTimeOffset liveCutoff, DateTimeOffset deletedRuleCutoff, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "automation-history-retention.sweep", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var batch = _options.BatchSize;
        // Counted from RETURNING: a statement with a data-modifying CTE reports no affected-row count to the driver.
        var removed = await _context.Database.SqlQuery<int>($"""
            WITH doomed AS (
                SELECT e.id
                FROM automation.automation_executions e
                WHERE e.status IN ('Succeeded', 'Failed', 'Cancelled', 'Skipped')
                  AND (COALESCE(e.finished_at, e.created_at) < {liveCutoff}
                       OR EXISTS (
                           SELECT 1
                           FROM automation.automation_rules r
                           WHERE r.id = e.rule_id AND r.status = 'Archived' AND r.updated_at < {deletedRuleCutoff}))
                ORDER BY e.created_at
                LIMIT {batch}
                FOR UPDATE OF e SKIP LOCKED),
            gone_steps AS (
                DELETE FROM automation.automation_execution_steps s
                USING doomed d
                WHERE s.execution_id = d.id)
            DELETE FROM automation.automation_executions e
            USING doomed d
            WHERE e.id = d.id
            RETURNING 1 AS "Value"
            """).ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return removed.Count;
    }
}

/// <summary>Hosted loop of <see cref="AutomationHistoryRetentionSweeper"/>; each pass runs in its own DI scope.</summary>
internal sealed class AutomationHistoryRetentionService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AutomationHistoryRetentionOptions _options;
    private readonly ILogger<AutomationHistoryRetentionService> _logger;

    public AutomationHistoryRetentionService(
        IServiceScopeFactory scopeFactory,
        IOptions<AutomationHistoryRetentionOptions> options,
        ILogger<AutomationHistoryRetentionService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("AutomationHistoryRetention is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<AutomationHistoryRetentionSweeper>();
                await sweeper.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AutomationHistoryRetention pass failed");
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
