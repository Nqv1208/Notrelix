using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Messaging;

namespace Notrelix.Infrastructure.Observability;

internal sealed class OutboxDiagnosticsService : IOutboxDiagnosticsService
{
    private readonly ApplicationDbContext _context;

    public OutboxDiagnosticsService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<OutboxStatsResult> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        var counts = await _context.Set<MessagingOutboxMessage>()
            .GroupBy(m => m.Status)
            .Select(g => new { status = g.Key, count = g.Count() })
            .ToListAsync(cancellationToken);

        var total = counts.Sum(c => c.count);
        var oldestPending = await _context.Set<MessagingOutboxMessage>()
            .Where(m => m.Status == "Pending")
            .OrderBy(m => m.CreatedAt)
            .Select(m => m.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return new OutboxStatsResult(
            total,
            counts.ToDictionary(c => c.status, c => c.count),
            oldestPending);
    }

    public async Task<List<OutboxMessageResult>> GetPendingAsync(int limit = 50, CancellationToken cancellationToken = default)
    {
        return await _context.Set<MessagingOutboxMessage>()
            .Where(m => m.Status == "Pending" || m.Status == "Processing")
            .OrderBy(m => m.CreatedAt)
            .Take(OutboxDiagnosticsLimits.Clamp(limit))
            .Select(m => new OutboxMessageResult(
                m.Id,
                m.MessageName,
                m.SourceContext,
                m.Status,
                m.RetryCount,
                m.CreatedAt,
                m.NextAttemptAt,
                m.ProcessingStartedAt,
                m.WorkspaceId))
            .ToListAsync(cancellationToken);
    }

    public async Task<List<OutboxMessageResult>> GetFailedAsync(int limit = 50, CancellationToken cancellationToken = default)
    {
        // 'Failed' covers both retryable rows and exhausted (dead-letter) terminal
        // rows; RetryCount >= MaxRetries distinguishes the dead-letter state.
        return await _context.Set<MessagingOutboxMessage>()
            .Where(m => m.Status == "Failed")
            .OrderByDescending(m => m.CreatedAt)
            .Take(OutboxDiagnosticsLimits.Clamp(limit))
            .Select(m => new OutboxMessageResult(
                m.Id,
                m.MessageName,
                m.SourceContext,
                m.Status,
                m.RetryCount,
                m.CreatedAt,
                m.NextAttemptAt,
                m.ProcessingStartedAt,
                m.WorkspaceId))
            .ToListAsync(cancellationToken);
    }

    public async Task<OutboxMessageDetailResult?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var detail = await _context.Set<MessagingOutboxMessage>()
            .Where(m => m.Id == id)
            .Select(m => new OutboxMessageDetailResult(
                m.Id,
                m.EventId,
                m.SourceEventId,
                m.MessageName,
                m.SchemaVersion,
                m.SourceContext,
                null,
                m.Status,
                m.RetryCount,
                m.MaxRetries,
                m.CreatedAt,
                m.NextAttemptAt,
                m.ProcessingStartedAt,
                m.ProcessedAt,
                m.ErrorMessage,
                m.WorkspaceId,
                m.ActorUserId,
                m.CorrelationId,
                m.CausationId))
            .FirstOrDefaultAsync(cancellationToken);
        // A producer wrote the failure text; the operator reads it with secrets masked and cut to a bounded length.
        return detail is null ? null : detail with { Error = OutboxErrorText.ForOperator(detail.Error) };
    }
}
