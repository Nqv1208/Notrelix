using Notrelix.Application.Features.Billing.PaymentMethods;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>Warns about payment methods that expire or were declined. Bound from <c>Billing:PaymentMethodNotices</c>.</summary>
public sealed class PaymentMethodNoticeOptions
{
    public const string SectionName = "Billing:PaymentMethodNotices";

    public bool Enabled { get; init; } = true;

    /// <summary>Time between passes. Default 1 hour: a notice is once per period, so a pass finds little to do.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Cards read per page within a pass. Default 100.</summary>
    public int PageSize { get; init; } = 100;
}

public sealed class PaymentMethodNoticeOptionsValidator : IValidateOptions<PaymentMethodNoticeOptions>
{
    public ValidateOptionsResult Validate(string? name, PaymentMethodNoticeOptions options)
    {
        if (options.Interval < TimeSpan.FromSeconds(5) || options.Interval > TimeSpan.FromDays(1))
            return ValidateOptionsResult.Fail($"{PaymentMethodNoticeOptions.SectionName}:Interval must be between 00:00:05 and 1.00:00:00.");
        if (options.PageSize is < 1 or > 1000)
            return ValidateOptionsResult.Fail($"{PaymentMethodNoticeOptions.SectionName}:PageSize must be between 1 and 1000.");
        return ValidateOptionsResult.Success;
    }
}

/// <summary>
/// The worker behind the payment method notices. Each pass runs in a worker scope; a failing card never stops the pass and a
/// failing pass never stops the worker. Time comes from the clock inside the runner.
/// </summary>
internal sealed class PaymentMethodNoticeService(
    IServiceScopeFactory scopeFactory,
    IOptions<PaymentMethodNoticeOptions> options,
    ILogger<PaymentMethodNoticeService> logger) : BackgroundService
{
    private readonly PaymentMethodNoticeOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("PaymentMethodNotices is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var summary = await scope.ServiceProvider
                    .GetRequiredService<PaymentMethodNoticeRunner>()
                    .RunOnceAsync(_options.PageSize, stoppingToken);
                if (summary.Total > 0)
                    logger.LogInformation("Payment method notices: {Sent} sent, {Failed} failed", summary.Sent, summary.Failed);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "PaymentMethodNotices pass failed");
            }

            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                var reminded = await scope.ServiceProvider
                    .GetRequiredService<BillingReminderRunner>()
                    .RunOnceAsync(_options.PageSize, stoppingToken);
                if (reminded > 0) logger.LogInformation("Billing reminders: {Sent} sent", reminded);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Billing reminders pass failed");
            }

            await Task.Delay(_options.Interval, stoppingToken);
        }
    }
}
