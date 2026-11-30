using Notrelix.Application.Common.SystemOperations;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Retention of the Inbox (UC-COL-F06, Lead decision L10). Bound from <c>Collaboration:Notifications:Retention</c>
/// and validated on start. A read or done entry goes after <see cref="ReadRetention"/>, any entry after
/// <see cref="MaxRetention"/>; Activity and Audit are other tables and are never touched.
/// </summary>
public sealed class NotificationRetentionOptions
{
    public const string SectionName = "Collaboration:Notifications:Retention";

    /// <summary>When false the sweep deletes nothing. Default true.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>How long an entry is kept once read or done, counted from then. Default 180 days.</summary>
    public TimeSpan ReadRetention { get; init; } = TimeSpan.FromDays(180);

    /// <summary>How long any entry is kept, read or not, counted from when it arrived. Default 365 days.</summary>
    public TimeSpan MaxRetention { get; init; } = TimeSpan.FromDays(365);

    /// <summary>Time between sweeps. Default 1 day.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Maximum rows deleted per transaction. Default 1000.</summary>
    public int BatchSize { get; init; } = 1000;
}

public sealed class NotificationRetentionOptionsValidator : IValidateOptions<NotificationRetentionOptions>
{
    public static readonly TimeSpan MinRetention = TimeSpan.FromDays(1);
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromDays(1);
    public const int MaxBatchSize = 10_000;

    public ValidateOptionsResult Validate(string? name, NotificationRetentionOptions options)
    {
        var failures = new List<string>();
        var section = NotificationRetentionOptions.SectionName;

        if (options.ReadRetention < MinRetention)
            failures.Add($"{section}:ReadRetention must be at least {MinRetention}.");
        if (options.MaxRetention < options.ReadRetention)
            failures.Add($"{section}:MaxRetention must be at least ReadRetention.");
        if (options.Interval < MinInterval || options.Interval > MaxInterval)
            failures.Add($"{section}:Interval must be between {MinInterval} and {MaxInterval}.");
        if (options.BatchSize is < 1 or > MaxBatchSize)
            failures.Add($"{section}:BatchSize must be between 1 and {MaxBatchSize}.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// One Inbox retention sweep, in bounded batches under the system (worker) tenant with the RLS worker scope:
/// first the recipient entries past their retention, then the notifications nobody holds any more. A
/// notification younger than the read retention is never removed, so one still being fanned out keeps its row.
/// Rows are claimed with <c>FOR UPDATE SKIP LOCKED</c>, so several instances can sweep at once.
/// </summary>
internal sealed class NotificationRetentionSweeper
{
    private static readonly SystemOperationReason SweepReason =
        new("Collaboration", "Delete Inbox entries past their retention period");

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IDateTimeProvider _clock;
    private readonly NotificationRetentionOptions _options;
    private readonly ILogger<NotificationRetentionSweeper> _logger;

    public NotificationRetentionSweeper(
        ApplicationDbContext context,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        IDateTimeProvider clock,
        IOptions<NotificationRetentionOptions> options,
        ILogger<NotificationRetentionSweeper> logger)
    {
        _context = context;
        _tenant = tenant;
        _rls = rls;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    /// <returns>The number of recipient entries and notifications deleted.</returns>
    public async Task<(int Entries, int Notifications)> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var readCutoff = now - _options.ReadRetention;
        var maxCutoff = now - _options.MaxRetention;

        var entries = await DrainAsync(batch => DeleteEntriesAsync(readCutoff, maxCutoff, batch, cancellationToken), cancellationToken);
        var notifications = await DrainAsync(batch => DeleteOrphansAsync(readCutoff, batch, cancellationToken), cancellationToken);

        if (entries + notifications > 0)
        {
            _logger.LogInformation("Notification retention removed {Entries} entries and {Notifications} notifications", entries, notifications);
        }

        return (entries, notifications);
    }

    private async Task<int> DrainAsync(Func<int, Task<int>> deleteBatch, CancellationToken cancellationToken)
    {
        var total = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var deleted = await deleteBatch(_options.BatchSize);
            total += deleted;
            if (deleted < _options.BatchSize) break;
        }
        return total;
    }

    private Task<int> DeleteEntriesAsync(DateTimeOffset readCutoff, DateTimeOffset maxCutoff, int batch, CancellationToken ct) =>
        InSystemTransactionAsync(() => _context.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM notifications.notification_recipients
            WHERE id IN (
                SELECT id
                FROM notifications.notification_recipients
                WHERE read_at < {readCutoff} OR done_at < {readCutoff} OR created_at < {maxCutoff}
                ORDER BY created_at
                LIMIT {batch}
                FOR UPDATE SKIP LOCKED)
            """, ct), ct);

    private Task<int> DeleteOrphansAsync(DateTimeOffset readCutoff, int batch, CancellationToken ct) =>
        InSystemTransactionAsync(() => _context.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM notifications.notification_items
            WHERE id IN (
                SELECT i.id
                FROM notifications.notification_items i
                WHERE i.created_at < {readCutoff}
                  AND NOT EXISTS (SELECT 1 FROM notifications.notification_recipients r WHERE r.notification_id = i.id)
                ORDER BY i.created_at
                LIMIT {batch}
                FOR UPDATE OF i SKIP LOCKED)
            """, ct), ct);

    private async Task<int> InSystemTransactionAsync(Func<Task<int>> work, CancellationToken ct)
    {
        using var system = new SystemContextScope(_tenant, _logger, "notification-retention.sweep", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(ct);
        await _rls.ApplyAsync(ct);
        var deleted = await work();
        await transaction.CommitAsync(ct);
        return deleted;
    }
}

/// <summary>Hosted loop of <see cref="NotificationRetentionSweeper"/>; each pass runs in its own DI scope.</summary>
internal sealed class NotificationRetentionService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly NotificationRetentionOptions _options;
    private readonly ILogger<NotificationRetentionService> _logger;

    public NotificationRetentionService(
        IServiceScopeFactory scopeFactory,
        IOptions<NotificationRetentionOptions> options,
        ILogger<NotificationRetentionService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("NotificationRetention is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<NotificationRetentionSweeper>();
                await sweeper.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "NotificationRetention pass failed");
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
