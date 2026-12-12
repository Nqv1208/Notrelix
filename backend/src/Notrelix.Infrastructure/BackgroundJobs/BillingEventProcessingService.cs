using Notrelix.Application.Features.Billing.Events;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>Applies stored provider events to subscription state. Bound from <c>Billing:EventProcessing</c>.</summary>
public sealed class BillingEventProcessingOptions
{
    public const string SectionName = "Billing:EventProcessing";

    public bool Enabled { get; init; } = true;

    /// <summary>Time between passes when the last pass found nothing to do. Default 30 seconds.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Events applied per pass. Default 100.</summary>
    public int BatchSize { get; init; } = 100;
}

public sealed class BillingEventProcessingOptionsValidator : IValidateOptions<BillingEventProcessingOptions>
{
    public ValidateOptionsResult Validate(string? name, BillingEventProcessingOptions options)
    {
        if (options.Interval < TimeSpan.FromSeconds(5) || options.Interval > TimeSpan.FromHours(1))
            return ValidateOptionsResult.Fail($"{BillingEventProcessingOptions.SectionName}:Interval must be between 00:00:05 and 01:00:00.");
        if (options.BatchSize is < 1 or > 1000)
            return ValidateOptionsResult.Fail($"{BillingEventProcessingOptions.SectionName}:BatchSize must be between 1 and 1000.");
        return ValidateOptionsResult.Success;
    }
}

/// <summary>
/// The worker that applies received provider events. Each pass runs in a worker scope; a failing event never stops the pass,
/// and a failing pass never stops the worker.
/// </summary>
internal sealed class BillingEventProcessingService(
    IServiceScopeFactory scopeFactory,
    IOptions<BillingEventProcessingOptions> options,
    ILogger<BillingEventProcessingService> logger) : BackgroundService
{
    private readonly BillingEventProcessingOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("BillingEventProcessing is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var summary = await scope.ServiceProvider
                    .GetRequiredService<BillingEventRunner>()
                    .RunOnceAsync(_options.BatchSize, stoppingToken);
                if (summary.Total > 0)
                {
                    logger.LogInformation(
                        "Billing events: {Applied} applied, {Superseded} superseded, {Parked} parked, {Failed} failed, {Skipped} skipped",
                        summary.Applied, summary.Superseded, summary.Parked, summary.Failed, summary.Skipped);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "BillingEventProcessing pass failed");
            }

            await Task.Delay(_options.Interval, stoppingToken);
        }
    }
}
