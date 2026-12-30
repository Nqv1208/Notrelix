using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>Makes the provider calls of pending billing operations. Bound from <c>Billing:OperationProcessing</c>.</summary>
public sealed class BillingOperationProcessingOptions
{
    public const string SectionName = "Billing:OperationProcessing";

    public bool Enabled { get; init; } = true;

    /// <summary>Time between passes. A person waits on the result, so it is short. Default 3 seconds.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Operations handled per pass. Default 20.</summary>
    public int BatchSize { get; init; } = 20;
}

public sealed class BillingOperationProcessingOptionsValidator : IValidateOptions<BillingOperationProcessingOptions>
{
    public ValidateOptionsResult Validate(string? name, BillingOperationProcessingOptions options)
    {
        if (options.Interval < TimeSpan.FromSeconds(1) || options.Interval > TimeSpan.FromMinutes(10))
            return ValidateOptionsResult.Fail($"{BillingOperationProcessingOptions.SectionName}:Interval must be between 00:00:01 and 00:10:00.");
        if (options.BatchSize is < 1 or > 200)
            return ValidateOptionsResult.Fail($"{BillingOperationProcessingOptions.SectionName}:BatchSize must be between 1 and 200.");
        return ValidateOptionsResult.Success;
    }
}

/// <summary>
/// The worker that makes the provider call of each pending checkout or portal operation. Each pass runs in a worker scope; a
/// failing operation never stops the pass, and a failing pass never stops the worker.
/// </summary>
internal sealed class BillingOperationProcessingService(
    IServiceScopeFactory scopeFactory,
    IOptions<BillingOperationProcessingOptions> options,
    ILogger<BillingOperationProcessingService> logger) : BackgroundService
{
    private readonly BillingOperationProcessingOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("BillingOperationProcessing is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var summary = await scope.ServiceProvider
                    .GetRequiredService<BillingOperationRunner>()
                    .RunOnceAsync(_options.BatchSize, stoppingToken);
                if (summary.Total > 0)
                {
                    logger.LogInformation(
                        "Billing operations: {Succeeded} succeeded, {Failed} failed, {Retrying} retrying, {Skipped} skipped",
                        summary.Succeeded, summary.Failed, summary.Retrying, summary.Skipped);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "BillingOperationProcessing pass failed");
            }

            await Task.Delay(_options.Interval, stoppingToken);
        }
    }
}
