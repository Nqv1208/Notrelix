using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Collaboration.Notifications.ChatDigest;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Notifications.NotificationEmail;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// The notification email job (UC-COL-D13): Collaboration.Notifications.Email. Bound from <c>Collaboration:NotificationEmail</c> and validated
/// on start. It runs on the one hosted-service pattern of the other jobs and the one mail path (the shared email outbox and its dispatcher).
/// See <c>backend/docs/operations/configuration-and-runtime.md</c>.
/// </summary>
public sealed class NotificationEmailOptions
{
    public const string SectionName = "Collaboration:NotificationEmail";

    /// <summary>When false the job queues nothing and settles nothing. Default true (a person's email cell still decides).</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Time between passes. Default 30 seconds; a pass that found a full batch runs again at once.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>A notification older than this when the job reaches it is settled without an email (the job was down). Default 24 hours.</summary>
    public TimeSpan MaxAge { get; init; } = TimeSpan.FromHours(24);

    /// <summary>The recipient rows settled per pass. Default 200.</summary>
    public int BatchSize { get; init; } = 200;
}

public sealed class NotificationEmailOptionsValidator : IValidateOptions<NotificationEmailOptions>
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromHours(1);
    public static readonly TimeSpan MinAge = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan MaxAgeLimit = TimeSpan.FromDays(7);
    public const int MaxBatch = 5_000;

    public ValidateOptionsResult Validate(string? name, NotificationEmailOptions options)
    {
        var failures = new List<string>();
        var section = NotificationEmailOptions.SectionName;
        if (options.Interval < MinInterval || options.Interval > MaxInterval)
            failures.Add($"{section}:Interval must be between {MinInterval} and {MaxInterval}.");
        if (options.MaxAge < MinAge || options.MaxAge > MaxAgeLimit)
            failures.Add($"{section}:MaxAge must be between {MinAge} and {MaxAgeLimit}.");
        if (options.BatchSize is < 1 or > MaxBatch)
            failures.Add($"{section}:BatchSize must be between 1 and {MaxBatch}.");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// One pass of the notification email job. It runs under the explicit system (worker) tenant context with the RLS worker scope (no RLS
/// bypass), in one transaction: each queued email is saved with the stamp on its recipient row, behind a savepoint, so a pass that fails part
/// way keeps what it saved and the next pass settles the rest, none twice. The mail itself is sent, retried and given up on by the shared
/// email dispatcher.
/// </summary>
internal sealed class NotificationEmailRunner(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    NotificationEmailComposer composer,
    IDateTimeProvider clock,
    IOptions<NotificationEmailOptions> options,
    ILogger<NotificationEmailRunner> logger)
{
    private static readonly SystemOperationReason Reason =
        new("Collaboration", "Email each new notification to its recipient when the recipient left email on for its type");

    public async Task<NotificationEmailRunResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "notification-email.run", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var result = await composer.RunAsync(options.Value.BatchSize, options.Value.MaxAge, clock.UtcNow, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (result.Queued > 0)
            logger.LogInformation(
                "Notification email queued {Queued} emails ({Settled} without email, {Duplicates} already queued)",
                result.Queued, result.Settled, result.Duplicates);
        return result;
    }
}

/// <summary>Hosted loop of <see cref="NotificationEmailRunner"/>; each pass runs in its own DI scope.</summary>
internal sealed class NotificationEmailService(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificationEmailOptions> options,
    ILogger<NotificationEmailService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("NotificationEmail is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var full = false;
            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var runner = scope.ServiceProvider.GetRequiredService<NotificationEmailRunner>();
                var result = await runner.RunOnceAsync(stoppingToken);
                full = result.Looked >= options.Value.BatchSize;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "NotificationEmail pass failed");
            }

            if (full)
                continue;

            try
            {
                await Task.Delay(options.Value.Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}

/// <summary>
/// The daily digest of notifications (UC-COL-D14): Collaboration.Notifications.Digest. Bound from <c>Collaboration:NotificationDigest</c> and
/// validated on start. The window is the same 24-hour UTC window as the chat digest, so both digests arrive together.
/// </summary>
public sealed class NotificationDigestOptions
{
    public const string SectionName = "Collaboration:NotificationDigest";

    /// <summary>When false nothing is queued. Default true (a person's digest email cell, off by default, still decides).</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Time between passes. Default 15 minutes.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>The windows before the latest a pass still sends, for a window the job missed. Default 1.</summary>
    public int CatchUpWindows { get; init; } = 1;

    /// <summary>The lines a digest lists before "and N more". Default 10.</summary>
    public int MaxItems { get; init; } = 10;

    /// <summary>The people looked at per query. Default 200.</summary>
    public int BatchSize { get; init; } = 200;
}

public sealed class NotificationDigestOptionsValidator : IValidateOptions<NotificationDigestOptions>
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromHours(6);
    public const int MaxLines = 50;
    public const int MaxCatchUpWindows = 7;
    public const int MaxBatch = 5_000;

    public ValidateOptionsResult Validate(string? name, NotificationDigestOptions options)
    {
        var failures = new List<string>();
        var section = NotificationDigestOptions.SectionName;
        if (options.Interval < MinInterval || options.Interval > MaxInterval)
            failures.Add($"{section}:Interval must be between {MinInterval} and {MaxInterval}.");
        if (options.CatchUpWindows is < 0 or > MaxCatchUpWindows)
            failures.Add($"{section}:CatchUpWindows must be between 0 and {MaxCatchUpWindows}.");
        if (options.MaxItems is < 1 or > MaxLines)
            failures.Add($"{section}:MaxItems must be between 1 and {MaxLines}.");
        if (options.BatchSize is < 1 or > MaxBatch)
            failures.Add($"{section}:BatchSize must be between 1 and {MaxBatch}.");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>One pass of the daily digest, under the system (worker) context with the RLS worker scope, in one transaction.</summary>
internal sealed class NotificationDigestRunner(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    NotificationDigestComposer composer,
    IDateTimeProvider clock,
    IOptions<NotificationDigestOptions> options,
    ILogger<NotificationDigestRunner> logger)
{
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    private static readonly SystemOperationReason Reason =
        new("Collaboration", "Queue the daily notification digest of each person who turned it on, once per day");

    public async Task<NotificationDigestRunResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        using var system = new SystemContextScope(tenant, logger, "notification-digest.run", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);
        var result = NotificationDigestRunResult.Empty;
        foreach (var window in ChatDigestWindow.Recent(now, Window, options.Value.CatchUpWindows))
        {
            var one = await composer.RunAsync(window, options.Value.MaxItems, options.Value.BatchSize, now, cancellationToken);
            if (one.Queued > 0)
                logger.LogInformation(
                    "Notification digest of window {Window} queued {Queued} emails ({AlreadyQueued} already queued)",
                    window.Key, one.Queued, one.AlreadyQueued);
            result = result.Plus(one);
        }

        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}

/// <summary>Hosted loop of <see cref="NotificationDigestRunner"/>; each pass runs in its own DI scope.</summary>
internal sealed class NotificationDigestService(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificationDigestOptions> options,
    ILogger<NotificationDigestService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("NotificationDigest is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                await scope.ServiceProvider.GetRequiredService<NotificationDigestRunner>().RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "NotificationDigest pass failed");
            }

            try
            {
                await Task.Delay(options.Value.Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
