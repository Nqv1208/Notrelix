using System.Collections.Concurrent;

namespace Notrelix.Infrastructure.Observability.HealthChecks;

/// <summary>
/// The alert of the health checks: the host runs every check of the process each 30 seconds and this writes one log line
/// when a check changes state, so a check that turns bad is seen without anybody asking <c>/health</c>. A check that stays
/// bad is not repeated; the framework's own line per run is switched off in <c>appsettings.json</c> for the same reason.
/// </summary>
public sealed class HealthStatusLog(ILogger<HealthStatusLog> logger) : IHealthCheckPublisher
{
    private readonly ConcurrentDictionary<string, HealthStatus> _last = new(StringComparer.Ordinal);

    public Task PublishAsync(HealthReport report, CancellationToken cancellationToken)
    {
        foreach (var (name, entry) in report.Entries)
        {
            var before = _last.GetValueOrDefault(name, HealthStatus.Healthy);
            _last[name] = entry.Status;
            if (before == entry.Status)
                continue;

            var level = entry.Status switch
            {
                HealthStatus.Healthy => LogLevel.Information,
                HealthStatus.Degraded => LogLevel.Warning,
                _ => LogLevel.Error,
            };
            logger.Log(level, entry.Exception, "Health check {HealthCheck} went from {Before} to {Status}: {Description}",
                name, before, entry.Status, entry.Description);
        }

        return Task.CompletedTask;
    }
}
