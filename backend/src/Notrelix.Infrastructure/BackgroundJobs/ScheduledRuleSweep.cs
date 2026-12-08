using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Automation.Events;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Automation.Scheduled;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Scheduled rules (UC-AUT-B05). Bound from <c>Automation:ScheduledRules</c> and validated on start.
/// </summary>
public sealed class ScheduledRuleOptions
{
    public const string SectionName = "Automation:ScheduledRules";

    /// <summary>When false no schedule fires. Default true.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Time between passes. Default one minute: a schedule fires within a minute of its time.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Maximum schedule rules read per batch. Default 200.</summary>
    public int BatchSize { get; init; } = 200;
}

public sealed class ScheduledRuleOptionsValidator : IValidateOptions<ScheduledRuleOptions>
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromHours(1);
    public const int MaxBatchSize = 5_000;

    public ValidateOptionsResult Validate(string? name, ScheduledRuleOptions options)
    {
        var failures = new List<string>();
        var section = ScheduledRuleOptions.SectionName;

        if (options.Interval < MinInterval || options.Interval > MaxInterval)
            failures.Add($"{section}:Interval must be between {MinInterval} and {MaxInterval}.");
        if (options.BatchSize is < 1 or > MaxBatchSize)
            failures.Add($"{section}:BatchSize must be between 1 and {MaxBatchSize}.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// One pass over the schedule rules. Every rule with a ScheduleTrigger gets exactly one <see cref="ScheduledJob"/>
/// whose next run is the next occurrence of its current schedule. A due occurrence of an Active, runnable rule
/// starts its executions through the rule evaluator with stable trigger ids, so a restart or a second worker cannot
/// start the same occurrence twice (the rule-and-trigger unique index refuses it). A workspace rule starts one execution
/// on the occurrence's id; a board rule (UC-AUT-B05) starts one per matching item, on an id derived from occurrence and item.
/// The job moves to the next occurrence in the same transaction that starts the execution.
///
/// Missed occurrences: a due occurrence is never replayed in a burst. With the <c>catch-up</c> policy the rule runs
/// once for the occurrence that came due (the earliest one not yet run), and the rest are dropped; with
/// <c>skip</c> nothing runs. A rule that is not Active when its occurrence comes due is not run and does not
/// catch up when it is enabled again: its job simply moves to the next occurrence.
/// </summary>
internal sealed class ScheduledRuleSweeper
{
    private static readonly SystemOperationReason SweepReason =
        new("Automation", "Start the scheduled rules whose occurrence came due");

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IDateTimeProvider _clock;
    private readonly N8nAutomationRuleEvaluator _evaluator;
    private readonly AutomationRuleStanding _standing;
    private readonly ScheduledRuleOptions _options;
    private readonly ILogger<ScheduledRuleSweeper> _logger;
    private readonly IAuditService _audit;

    public ScheduledRuleSweeper(
        ApplicationDbContext context,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        IDateTimeProvider clock,
        N8nAutomationRuleEvaluator evaluator,
        AutomationRuleStanding standing,
        IOptions<ScheduledRuleOptions> options,
        ILogger<ScheduledRuleSweeper> logger,
        IAuditService audit)
    {
        _audit = audit;
        _standing = standing;
        _context = context;
        _tenant = tenant;
        _rls = rls;
        _clock = clock;
        _evaluator = evaluator;
        _options = options.Value;
        _logger = logger;
    }

    /// <returns>The number of occurrences that started an execution.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var started = 0;
        Guid? after = null;
        while (!cancellationToken.IsCancellationRequested)
        {
            var ids = await ReadBatchAsync(after, cancellationToken);
            foreach (var id in ids)
            {
                try
                {
                    if (await ProcessRuleAsync(id, cancellationToken)) started++;
                }
                catch (DbUpdateException ex)
                {
                    // Another worker committed the same occurrence first (the trigger id is unique). Nothing to do.
                    _logger.LogInformation(ex, "Scheduled rule {RuleId} was handled by another pass", id);
                }
            }

            if (ids.Count < _options.BatchSize) break;
            after = ids[^1];
        }

        if (started > 0)
            _logger.LogInformation("Scheduled rule pass started {Count} occurrences", started);
        return started;
    }

    private async Task<List<Guid>> ReadBatchAsync(Guid? after, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "scheduled-rules.read", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var ids = await _context.AutomationRules
            .AsNoTracking()
            .Where(rule => rule.Configuration.Trigger.Type == "ScheduleTrigger"
                           && (after == null || rule.Id.CompareTo(after.Value) > 0))
            .OrderBy(rule => rule.Id)
            .Take(_options.BatchSize)
            .Select(rule => rule.Id)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ids;
    }

    /// <returns>True when an execution was started for a due occurrence.</returns>
    private async Task<bool> ProcessRuleAsync(Guid ruleId, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "scheduled-rules.run", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var rule = await _context.AutomationRules.FirstOrDefaultAsync(r => r.Id == ruleId, cancellationToken);
        if (rule is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        if (!ScheduleTriggerConfiguration.TryParse(rule.Configuration.Trigger.Configuration, out var schedule, out var reason))
        {
            // Not a schedule the runtime can run: nothing to start, and nothing is changed.
            _logger.LogWarning("Scheduled rule {RuleId} is not runnable: {Reason}", ruleId, reason);
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var now = _clock.UtcNow;
        var definition = schedule!.ToDefinition();
        var job = await _context.ScheduledJobs.FirstOrDefaultAsync(j => j.RuleId == ruleId, cancellationToken);
        var active = rule.Status == AutomationRuleStatus.Active;

        if (job is null)
        {
            // A rule that is not running yet gets its job when it is enabled, so nothing it missed while off is replayed.
            if (active)
            {
                _context.ScheduledJobs.Add(ScheduledJob.Create(
                    rule.AccountId, rule.WorkspaceId, rule.Id, definition, now,
                    ScheduleOccurrences.NextAfter(schedule, now)));
            }

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        if (job.Schedule.CronExpression != definition.CronExpression || job.Schedule.TimeZone != definition.TimeZone)
        {
            // The schedule was edited: the new schedule's next occurrence counts from now.
            job.Reschedule(definition, ScheduleOccurrences.NextAfter(schedule, now), now);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        if (job.NextRunAt is not { } due || due > now)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var next = ScheduleOccurrences.NextAfter(schedule, now);
        var fire = active && schedule.Missed == ScheduleMissedPolicy.CatchUp;
        if (fire)
        {
            // The runner and targets must still pass the enable checks: a rule that fails them is stopped visibly
            // and never fired, and its occurrence is advanced so it does not burst on the next pass.
            var stop = await _standing.FindStopReasonAsync(rule, cancellationToken);
            if (stop is not null)
            {
                await AutomationRuleAudit.DisableByPlatformAsync(_audit, rule, stop, now, cancellationToken);
                _logger.LogWarning("Scheduled rule {RuleId} was stopped instead of fired: {Reason}", ruleId, stop);
                fire = false;
            }
        }

        if (fire)
        {
            var occurrence = OccurrenceId(rule.Id, due);
            if (rule.BoardId is null)
            {
                await _evaluator.ExecuteScheduledAsync(
                    rule.Id, rule.AccountId, rule.WorkspaceId, occurrence, due, cancellationToken);
            }
            else
            {
                // UC-AUT-B05: a board occurrence acts on each matching live item of its board, one execution per item.
                await _evaluator.ExecuteScheduledBoardAsync(
                    rule.Id, rule.AccountId, rule.WorkspaceId, occurrence, due, cancellationToken);
            }

            job.MarkRunCompleted(next, now);
        }
        else
        {
            job.Reschedule(definition, next, now);
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return fire;
    }

    /// <summary>The stable id of one occurrence of one rule: the same occurrence always has the same id.</summary>
    public static Guid OccurrenceId(Guid ruleId, DateTimeOffset dueAt)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes($"scheduled-occurrence:{ruleId:N}:{dueAt.UtcTicks}"));
        return new Guid(hash);
    }
}

/// <summary>Hosted loop of <see cref="ScheduledRuleSweeper"/>; each pass runs in its own worker DI scope.</summary>
internal sealed class ScheduledRuleService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ScheduledRuleOptions _options;
    private readonly ILogger<ScheduledRuleService> _logger;

    public ScheduledRuleService(
        IServiceScopeFactory scopeFactory,
        IOptions<ScheduledRuleOptions> options,
        ILogger<ScheduledRuleService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("ScheduledRules is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<ScheduledRuleSweeper>();
                await sweeper.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "ScheduledRules pass failed");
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
