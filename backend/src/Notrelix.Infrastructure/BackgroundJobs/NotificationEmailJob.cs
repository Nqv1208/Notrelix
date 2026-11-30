using Notrelix.Application.Common.SystemOperations;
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
