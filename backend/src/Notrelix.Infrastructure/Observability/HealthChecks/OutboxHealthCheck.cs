using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Messaging;

namespace Notrelix.Infrastructure.Observability.HealthChecks;

public sealed class OutboxHealthCheckOptions
{
    public int DegradedPendingAgeMinutes { get; init; } = 5;
    public int UnhealthyPendingAgeMinutes { get; init; } = 15;
    public int UnhealthyDeadLetterCount { get; init; } = 1;
}

public sealed class OutboxHealthCheckOptionsValidator : IValidateOptions<OutboxHealthCheckOptions>
{
    public const string SectionName = "HealthChecks:Outbox";

    public ValidateOptionsResult Validate(string? name, OutboxHealthCheckOptions options)
    {
        if (options.DegradedPendingAgeMinutes < 1)
            return ValidateOptionsResult.Fail($"{SectionName}:DegradedPendingAgeMinutes must be at least 1.");

        if (options.UnhealthyPendingAgeMinutes <= options.DegradedPendingAgeMinutes)
        {
            return ValidateOptionsResult.Fail(
                $"{SectionName}:UnhealthyPendingAgeMinutes must be greater than DegradedPendingAgeMinutes " +
                $"({options.DegradedPendingAgeMinutes}).");
        }

        return options.UnhealthyDeadLetterCount < 1
            ? ValidateOptionsResult.Fail($"{SectionName}:UnhealthyDeadLetterCount must be at least 1.")
            : ValidateOptionsResult.Success;
    }
}

/// <summary>
/// The outbox backlog and its dead letters. It reads as the worker login: the outbox has no read policy for the
/// application login, for which every row is invisible and an outbox full of dead letters would look healthy.
/// </summary>
public sealed class OutboxHealthCheck : IHealthCheck
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OutboxHealthCheckOptions _options;

    public OutboxHealthCheck(IServiceScopeFactory scopeFactory, IOptions<OutboxHealthCheckOptions> options)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = _scopeFactory.CreateWorkerAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<MessagingOutboxMessage>();
            var now = DateTimeOffset.UtcNow;

            var oldestPending = await outbox
                .Where(m => m.Status == "Pending")
                .MinAsync(m => (DateTimeOffset?)m.CreatedAt, cancellationToken);

            var failedCount = await outbox
                .CountAsync(m => m.Status == "Failed", cancellationToken);

            var deadLetterCount = await outbox
                .CountAsync(
                    m => m.Status == "Failed" && m.RetryCount >= m.MaxRetries,
                    cancellationToken);

            if (deadLetterCount >= _options.UnhealthyDeadLetterCount)
                return HealthCheckResult.Unhealthy(
                    $"Dead-letter count: {deadLetterCount}");

            if (oldestPending.HasValue)
            {
                var age = now - oldestPending.Value;
                if (age.TotalMinutes >= _options.UnhealthyPendingAgeMinutes)
                    return HealthCheckResult.Unhealthy(
                        $"Oldest pending message age: {age.TotalMinutes:F1} min");
                if (age.TotalMinutes >= _options.DegradedPendingAgeMinutes)
                    return HealthCheckResult.Degraded(
                        $"Oldest pending message age: {age.TotalMinutes:F1} min");
            }

            var description = $"Pending healthy. Oldest age: {oldestPending?.ToString() ?? "none"}";
            if (failedCount > 0)
                description += $". Failed count: {failedCount}";

            return HealthCheckResult.Healthy(description);
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Outbox health check failed", ex);
        }
    }
}
