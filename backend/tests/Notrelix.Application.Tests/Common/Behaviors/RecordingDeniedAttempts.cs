using Notrelix.Application.Common.Auditing;

namespace Notrelix.Application.Tests.Common.Behaviors;

/// <summary>Captures denied-attempt records in memory for pipeline tests.</summary>
public sealed class RecordingDeniedAttempts : IDeniedAttemptRecorder
{
    private readonly List<DeniedAttempt> _attempts = [];

    public IReadOnlyList<DeniedAttempt> Attempts => _attempts;

    public Task RecordAsync(DeniedAttempt attempt, CancellationToken cancellationToken)
    {
        _attempts.Add(attempt);
        return Task.CompletedTask;
    }
}
