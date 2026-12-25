using Notrelix.Application.Features.Automation.Operator;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Observability.Metrics;

namespace Notrelix.Infrastructure.Observability.HealthChecks;

/// <summary>
/// The alert on the Automation queue: a run that waits, or that started and got no outcome, for longer than
/// <see cref="AutomationBacklogPolicy"/> allows. It reads as the worker login, across every workspace, and says counts and
/// ages only. The host runs it each 30 seconds, so it also keeps the gauges of the queue current.
/// </summary>
public sealed class AutomationHealthCheck(IServiceScopeFactory scopeFactory, MetricsService metrics) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateWorkerAsyncScope();
            var backlog = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database
                .SqlQuery<Backlog>($"""
                    SELECT count(*) FILTER (WHERE status = 'Queued')::integer AS queued,
                           min(created_at) FILTER (WHERE status = 'Queued') AS queued_at,
                           count(*) FILTER (WHERE status = 'Running')::integer AS running,
                           min(started_at) FILTER (WHERE status = 'Running') AS running_at
                      FROM automation.automation_executions
                     WHERE status IN ('Queued', 'Running')
                    """)
                .SingleAsync(cancellationToken);

            var now = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>().UtcNow;
            var queuedAge = AutomationBacklogPolicy.AgeOf(backlog.QueuedAt, now);
            var runningAge = AutomationBacklogPolicy.AgeOf(backlog.RunningAt, now);
            metrics.UpdateAutomationBacklog(backlog.Queued, queuedAge, backlog.Running, runningAge);

            var description = $"Automation runs: {backlog.Queued} queued, the oldest for {queuedAge.TotalMinutes:F1} minutes; "
                + $"{backlog.Running} running, the oldest for {runningAge.TotalMinutes:F1} minutes";
            return AutomationBacklogPolicy.StateOf(queuedAge > runningAge ? queuedAge : runningAge) switch
            {
                AutomationBacklogState.Stalled => HealthCheckResult.Unhealthy(description),
                AutomationBacklogState.Lagging => HealthCheckResult.Degraded(description),
                _ => HealthCheckResult.Healthy(description),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("The Automation queue could not be read.", ex);
        }
    }

    private sealed class Backlog
    {
        public int Queued { get; set; }
        public DateTimeOffset? QueuedAt { get; set; }
        public int Running { get; set; }
        public DateTimeOffset? RunningAt { get; set; }
    }
}
