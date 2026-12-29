using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Events.Integrations;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Outgoing webhook deliveries that wait for a receiver's Retry-After. Bound from
/// <c>Integrations:WebhookRetry</c> and validated on start.
/// </summary>
public sealed class IntegrationWebhookRetryOptions
{
    public const string SectionName = "Integrations:WebhookRetry";

    /// <summary>When false no waiting delivery is sent again. Default true.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Time between passes. Default ten seconds: a wait ends within about ten seconds of its time.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long a pass holds a due delivery while its message is on the way. Default five minutes.</summary>
    public TimeSpan Lease { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Maximum waiting deliveries read per pass. Default 200.</summary>
    public int BatchSize { get; init; } = 200;
}

public sealed class IntegrationWebhookRetryOptionsValidator : IValidateOptions<IntegrationWebhookRetryOptions>
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromMinutes(5);
    public const int MaxBatchSize = 5_000;

    public ValidateOptionsResult Validate(string? name, IntegrationWebhookRetryOptions options)
    {
        var failures = new List<string>();
        var section = IntegrationWebhookRetryOptions.SectionName;

        if (options.Interval < MinInterval || options.Interval > MaxInterval)
            failures.Add($"{section}:Interval must be between {MinInterval} and {MaxInterval}.");
        if (options.Lease < TimeSpan.FromSeconds(30) || options.Lease > TimeSpan.FromMinutes(15))
            failures.Add($"{section}:Lease must be between 30 seconds and 15 minutes.");
        if (options.BatchSize is < 1 or > MaxBatchSize)
            failures.Add($"{section}:BatchSize must be between 1 and {MaxBatchSize}.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// One pass over the waiting webhook deliveries. A delivery whose Retry-After wait has ended (<c>next_attempt_at</c> not
/// after now) is sent again: the sweep claims it with one conditional update that moves its wait to a lease, then publishes
/// the same dispatch message (same delivery identity, same payload) so the dispatch consumer does the send with its usual
/// checks (tenant, connection state, account, attempt budget). Two passes or two workers cannot both claim the same wait:
/// the second update matches no row. The event id is derived from the delivery and its attempt count, so a message
/// published twice is recognised as one.
/// </summary>
internal sealed class IntegrationWebhookRetrySweeper
{
    private static readonly SystemOperationReason SweepReason =
        new("Integrations", "Send again the webhook deliveries whose Retry-After wait has ended");

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IDateTimeProvider _clock;
    private readonly IIntegrationEventBus _bus;
    private readonly IntegrationWebhookRetryOptions _options;
    private readonly ILogger<IntegrationWebhookRetrySweeper> _logger;

    public IntegrationWebhookRetrySweeper(
        ApplicationDbContext context,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        IDateTimeProvider clock,
        IIntegrationEventBus bus,
        IOptions<IntegrationWebhookRetryOptions> options,
        ILogger<IntegrationWebhookRetrySweeper> logger)
    {
        _context = context;
        _tenant = tenant;
        _rls = rls;
        _clock = clock;
        _bus = bus;
        _options = options.Value;
        _logger = logger;
    }

    /// <returns>The number of waiting deliveries sent again in this pass.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var due = await ReadDueAsync(cancellationToken);
        var sent = 0;
        foreach (var (deliveryId, dueAt) in due)
        {
            try
            {
                if (await ClaimAndPublishAsync(deliveryId, dueAt, cancellationToken)) sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One delivery that cannot be claimed or published must not hold back the others of the pass.
                _logger.LogError(ex, "Webhook delivery {DeliveryId} could not be sent again", deliveryId);
            }
        }

        if (sent > 0)
            _logger.LogInformation("Webhook retry pass sent {Count} waiting deliveries again", sent);
        return sent;
    }

    private async Task<List<(Guid DeliveryId, DateTimeOffset DueAt)>> ReadDueAsync(CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "webhook-retry.read", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var now = _clock.UtcNow;
        var rows = await _context.OutboundDeliveryLog
            .AsNoTracking()
            .Where(d => d.Status == OutboundDeliveryStatus.Retrying
                        && d.NextAttemptAt != null
                        && d.NextAttemptAt <= now)
            .OrderBy(d => d.NextAttemptAt)
            .Take(_options.BatchSize)
            .Select(d => new { d.Id, DueAt = d.NextAttemptAt!.Value })
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows.Select(r => (r.Id, r.DueAt)).ToList();
    }

    /// <returns>True when the message was published for this delivery.</returns>
    private async Task<bool> ClaimAndPublishAsync(Guid deliveryId, DateTimeOffset dueAt, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "webhook-retry.claim", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var now = _clock.UtcNow;
        var lease = now + _options.Lease;
        var claimed = await _context.OutboundDeliveryLog
            .Where(d => d.Id == deliveryId
                        && d.Status == OutboundDeliveryStatus.Retrying
                        && d.NextAttemptAt == dueAt)
            .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.NextAttemptAt, (DateTimeOffset?)lease), cancellationToken);
        if (claimed == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var row = await _context.OutboundDeliveryLog.SingleAsync(d => d.Id == deliveryId, cancellationToken);
        if (row.RetryPayloadJson is null || row.RetryOccurredAt is null)
        {
            // A wait always keeps its message, so this is not reached in practice. Nothing can be sent: the delivery is failed
            // with the class and status it already carries, so the sweep does not pick it up again.
            _logger.LogWarning("Webhook delivery {DeliveryId} had a wait with no stored message", deliveryId);
            row.RecordFailed(row.ResponseStatusCode, row.FailureClass ?? OutboundDeliveryFailureClass.ReceiverRejected, now);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        // The connection shows rate-limited while its latest wait runs: once that wait is due, the mark goes, whatever the send
        // then decides (a paused or removed connection included), so health never stays rate-limited after the wait.
        var cleared = await _context.IntegrationConnections
            .Where(c => c.Id == row.ConnectionId && c.RateLimitedUntil != null && c.RateLimitedUntil <= now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.RateLimitedUntil, (DateTimeOffset?)null), cancellationToken);

        await _bus.PublishAsync(new IntegrationWebhookDispatchRequestedV1(
            EventId: Derive(deliveryId, row.AttemptCount),
            DeliveryId: deliveryId,
            ConnectionId: row.ConnectionId,
            DeliveryType: row.EventType,
            AccountIdValue: row.AccountId,
            WorkspaceIdValue: row.WorkspaceId,
            OccurredAt: row.RetryOccurredAt.Value,
            CorrelationId: deliveryId,
            PayloadJson: row.RetryPayloadJson), cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        // After the commit, or an open page could read the mark that this pass takes away (UC-INT-K04).
        if (cleared > 0)
            await _bus.PublishAsync(new IntegrationConnectionChangedV1(
                Guid.CreateVersion7(), row.AccountId, row.WorkspaceId, CorrelationId: deliveryId, OccurredAt: now), cancellationToken);
        return true;
    }

    /// <summary>The event id of one attempt of one delivery: the same attempt always has the same id.</summary>
    private static Guid Derive(Guid deliveryId, int attemptCount)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes($"webhook-retry:{deliveryId:N}:{attemptCount}"));
        return new Guid(hash);
    }
}

/// <summary>Hosted loop of <see cref="IntegrationWebhookRetrySweeper"/>; each pass runs in its own worker DI scope.</summary>
internal sealed class IntegrationWebhookRetryService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IntegrationWebhookRetryOptions _options;
    private readonly ILogger<IntegrationWebhookRetryService> _logger;

    public IntegrationWebhookRetryService(
        IServiceScopeFactory scopeFactory,
        IOptions<IntegrationWebhookRetryOptions> options,
        ILogger<IntegrationWebhookRetryService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("IntegrationWebhookRetry is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<IntegrationWebhookRetrySweeper>();
                await sweeper.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "IntegrationWebhookRetry pass failed");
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
