using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Notrelix.Infrastructure.Observability.HealthChecks;

namespace Notrelix.Infrastructure.Tests.Observability;

public sealed class HealthStatusLogTests
{
    private readonly RecordingLogger _logger = new();
    private readonly HealthStatusLog _log;

    public HealthStatusLogTests() => _log = new HealthStatusLog(_logger);

    [Fact]
    public async Task ACheckThatTurnsBad_IsLoggedOnce_AndAgainWhenItRecovers()
    {
        await PublishAsync(HealthStatus.Healthy);
        _logger.Lines.Should().BeEmpty("a healthy start is not news");

        await PublishAsync(HealthStatus.Degraded, "Oldest pending message age: 6.0 min");
        await PublishAsync(HealthStatus.Degraded, "Oldest pending message age: 6.5 min");
        await PublishAsync(HealthStatus.Unhealthy, "Oldest pending message age: 15.0 min");
        await PublishAsync(HealthStatus.Healthy);

        _logger.Lines.Select(l => l.Level).Should().Equal(LogLevel.Warning, LogLevel.Error, LogLevel.Information);
        _logger.Lines[0].Text.Should().Be("Health check outbox went from Healthy to Degraded: Oldest pending message age: 6.0 min");
    }

    [Fact]
    public async Task ACheckThatIsBadFromTheStart_IsLogged()
    {
        await PublishAsync(HealthStatus.Unhealthy, "Dead-letter count: 1");

        _logger.Lines.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Error);
    }

    private Task PublishAsync(HealthStatus status, string? description = null) =>
        _log.PublishAsync(
            new HealthReport(
                new Dictionary<string, HealthReportEntry> { ["outbox"] = new(status, description, TimeSpan.Zero, null, null) },
                TimeSpan.Zero),
            CancellationToken.None);

    private sealed class RecordingLogger : ILogger<HealthStatusLog>
    {
        public List<(LogLevel Level, string Text)> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add((logLevel, formatter(state, exception)));
    }
}
