namespace Notrelix.Application.Features.Billing.Events;

/// <summary>The store that applies stored provider events. Each call handles one event in its own unit of work.</summary>
public interface IBillingEventStore
{
    /// <summary>Ids of events to apply now: Received ones, and Parked ones whose back-off has passed.</summary>
    Task<IReadOnlyList<Guid>> ListPendingAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Applies one event. Returns null when the event is no longer pending or another worker holds it (skipped). Any
    /// exception rolls the event's unit of work back, so the event stays pending or is failed through <see cref="FailAsync"/>.
    /// </summary>
    Task<BillingEventOutcomeKind?> ApplyAsync(Guid eventId, CancellationToken cancellationToken);

    /// <summary>Marks one event Failed with a fixed reason. It never carries the payload.</summary>
    Task FailAsync(Guid eventId, string reason, CancellationToken cancellationToken);
}

public sealed record BillingEventRunSummary(int Applied, int Superseded, int Parked, int Failed, int Skipped)
{
    public int Total => Applied + Superseded + Parked + Failed + Skipped;
}

/// <summary>
/// Applies the pending provider events, one at a time. A failure on one event is recorded as Failed and never stops the rest
/// of the batch. Runs under the background login from the worker, never inside the webhook request.
/// </summary>
public sealed class BillingEventRunner(IBillingEventStore store, IDateTimeProvider clock, ILogger<BillingEventRunner> logger)
{
    /// <summary>Parks before an event is failed for good. The back-off is <see cref="ParkBackoffSeconds"/> per park.</summary>
    public const int MaxParkAttempts = 12;
    public const int ParkBackoffSeconds = 30;

    public async Task<BillingEventRunSummary> RunOnceAsync(int batchSize, CancellationToken cancellationToken)
    {
        var ids = await store.ListPendingAsync(clock.UtcNow, batchSize, cancellationToken);
        var applied = 0; var superseded = 0; var parked = 0; var failed = 0; var skipped = 0;

        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var kind = await store.ApplyAsync(id, cancellationToken);
                switch (kind)
                {
                    case BillingEventOutcomeKind.Applied: applied++; break;
                    case BillingEventOutcomeKind.Superseded: superseded++; break;
                    case BillingEventOutcomeKind.Parked: parked++; break;
                    case BillingEventOutcomeKind.Failed: failed++; break;
                    default: skipped++; break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // The exception text is not logged: it may echo the payload. The type is enough to diagnose.
                logger.LogError("Billing event {EventId} could not be applied ({ExceptionType}); recorded as Failed", id, ex.GetType().Name);
                failed++;
                try
                {
                    await store.FailAsync(id, "The event could not be applied.", cancellationToken);
                }
                catch (Exception recordFailure) when (recordFailure is not OperationCanceledException)
                {
                    logger.LogError("Billing event {EventId} could not be recorded as Failed ({ExceptionType})", id, recordFailure.GetType().Name);
                }
            }
        }

        return new BillingEventRunSummary(applied, superseded, parked, failed, skipped);
    }
}
