using Notrelix.Application.Features.Billing.InvoiceProfiles;
using Notrelix.Application.Features.Billing.Lifecycle;
using Notrelix.Application.Features.Billing.Subscriptions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>Advances platform-managed subscriptions through their lifecycle. Bound from <c>Billing:Lifecycle</c>.</summary>
public sealed class BillingLifecycleOptions
{
    public const string SectionName = "Billing:Lifecycle";

    /// <summary>Unset means on, except in the Testing environment, where it is off so a test host never races its own seed data.</summary>
    public bool? Enabled { get; init; }

    /// <summary>Time between passes. Default 1 minute.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Accounts and subscriptions handled per pass. Default 100.</summary>
    public int BatchSize { get; init; } = 100;

    /// <summary>Time between comparisons with the payment provider, which read it once per paying account. Default 6 hours.</summary>
    public TimeSpan ReconcileInterval { get; init; } = TimeSpan.FromHours(6);
}

public sealed class BillingLifecycleOptionsValidator : IValidateOptions<BillingLifecycleOptions>
{
    public ValidateOptionsResult Validate(string? name, BillingLifecycleOptions options)
    {
        if (options.Interval < TimeSpan.FromSeconds(5) || options.Interval > TimeSpan.FromHours(1))
            return ValidateOptionsResult.Fail($"{BillingLifecycleOptions.SectionName}:Interval must be between 00:00:05 and 01:00:00.");
        if (options.ReconcileInterval < TimeSpan.FromMinutes(5) || options.ReconcileInterval > TimeSpan.FromDays(1))
            return ValidateOptionsResult.Fail($"{BillingLifecycleOptions.SectionName}:ReconcileInterval must be between 00:05:00 and 1.00:00:00.");
        if (options.BatchSize is < 1 or > 1000)
            return ValidateOptionsResult.Fail($"{BillingLifecycleOptions.SectionName}:BatchSize must be between 1 and 1000.");
        return ValidateOptionsResult.Success;
    }
}

/// <summary>
/// The worker behind the subscription lifecycle and the number of members the provider bills, and the comparison with the provider. Each pass runs in a worker scope; a failing subscription never stops the
/// pass and a failing pass never stops the worker. Time comes from the clock inside the runner.
/// </summary>
internal sealed class BillingLifecycleService(
    IServiceScopeFactory scopeFactory,
    IOptions<BillingLifecycleOptions> options,
    IHostEnvironment environment,
    ILogger<BillingLifecycleService> logger) : BackgroundService
{
    private readonly BillingLifecycleOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_options.Enabled ?? !environment.IsEnvironment("Testing")))
        {
            logger.LogInformation("BillingLifecycle is disabled");
            return;
        }

        long? reconciled = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var summary = await scope.ServiceProvider
                    .GetRequiredService<BillingLifecycleRunner>()
                    .RunOnceAsync(_options.BatchSize, stoppingToken);
                if (summary.Total > 0)
                {
                    logger.LogInformation(
                        "Billing lifecycle: {Created} default subscriptions created, {TrialsEnded} trials ended, {Renewed} renewed, {Expired} expired, {Canceled} canceled, {Failed} failed",
                        summary.Created, summary.TrialsEnded, summary.Renewed, summary.Expired, summary.Canceled, summary.Failed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "BillingLifecycle pass failed");
            }

            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var settled = await scope.ServiceProvider
                    .GetRequiredService<BillingSeatQuantityRunner>()
                    .RunOnceAsync(_options.BatchSize, stoppingToken);
                if (settled > 0) logger.LogInformation("Billed members brought up to date for {Count} subscriptions", settled);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Billed members pass failed");
            }

            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var sent = await scope.ServiceProvider
                    .GetRequiredService<InvoiceProfileSyncRunner>()
                    .RunOnceAsync(_options.BatchSize, stoppingToken);
                if (sent > 0) logger.LogInformation("Invoice details sent to the payment provider for {Count} accounts", sent);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Invoice details pass failed");
            }

            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var stopped = await scope.ServiceProvider
                    .GetRequiredService<BillingAccountClosureRunner>()
                    .RunOnceAsync(_options.BatchSize, stoppingToken);
                if (stopped > 0) logger.LogInformation("Billing of closed accounts stopped for {Count} subscriptions", stopped);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Closed accounts billing pass failed");
            }

            if (reconciled is not { } since || TimeProvider.System.GetElapsedTime(since) >= _options.ReconcileInterval)
            {
                reconciled = TimeProvider.System.GetTimestamp();
                try
                {
                    await using var scope = scopeFactory.CreateWorkerAsyncScope();
                    var differences = await scope.ServiceProvider
                        .GetRequiredService<BillingReconciliationRunner>()
                        .RunOnceAsync(_options.BatchSize, stoppingToken);
                    if (differences > 0) logger.LogWarning("Billing differed from the payment provider for {Count} subscriptions", differences);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Billing reconciliation pass failed");
                }

                try
                {
                    await using var scope = scopeFactory.CreateWorkerAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<BillingUsageRepairRunner>().RunOnceAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Usage repair pass failed");
                }
            }

            await Task.Delay(_options.Interval, stoppingToken);
        }
    }
}
