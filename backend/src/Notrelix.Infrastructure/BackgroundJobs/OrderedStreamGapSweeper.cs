using Notrelix.Infrastructure.Messaging;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Messaging.Options;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Closes the gaps that never close: an event parked longer than the gap timeout is dead-lettered with reason GapTimeout.
/// The consumer's cursor is left where it is, so a late predecessor is still applied in order; the dead letters stay in
/// <c>messaging.parked_events</c> for an operator to inspect.
/// </summary>
internal sealed class OrderedStreamGapSweeper : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OrderedDeliveryOptions _options;
    private readonly ILogger<OrderedStreamGapSweeper> _logger;

    public OrderedStreamGapSweeper(
        IServiceScopeFactory scopeFactory,
        IOptions<OrderedDeliveryOptions> options,
        ILogger<OrderedStreamGapSweeper> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                var store = scope.ServiceProvider.GetRequiredService<IOrderedStreamStore>();
                var now = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().UtcNow;
                var deadLettered = await store.DeadLetterExpiredAsync(
                    now - TimeSpan.FromSeconds(_options.GapTimeoutSeconds), now, stoppingToken);
                if (deadLettered > 0)
                {
                    _logger.LogWarning(
                        "Ordered delivery: {Count} parked event(s) waited longer than {Timeout}s for a missing predecessor and were dead-lettered ({Reason})",
                        deadLettered, _options.GapTimeoutSeconds, ParkedEventDeadLetterReasons.GapTimeout);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ordered stream gap sweep failed");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_options.SweepIntervalSeconds), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
