using Notrelix.Application.Common.Exceptions;
using Notrelix.Application.Common.Messaging;
using Notrelix.Application.Features.Operators.Public.Audit;
using Notrelix.Application.Features.Operators.Public.DeadLetters;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Operators;

/// <summary>
/// The operator's dead-letter actions (UC-PLT-H05) under the <c>notrelix_operator</c> login. That login holds no privilege on
/// the outbox table; it calls two owner-defined functions (047_operator_dead_letters.sql). One returns dead-letter metadata
/// and never a payload. The other is a single conditional UPDATE, so two operators acting at once cannot both win. The
/// change commits with its audit row in one transaction.
/// </summary>
internal sealed class OperatorDeadLetters : IOperatorDeadLetters
{
    internal const string DiscardedErrorCode = "OperatorDiscarded";

    private readonly ApplicationDbContext _context;
    private readonly IOperatorAuditTrail _audit;
    private readonly IOperatorChangeCommit _commit;
    private readonly IDateTimeProvider _clock;

    public OperatorDeadLetters(ApplicationDbContext context, IOperatorAuditTrail audit, IOperatorChangeCommit commit, IDateTimeProvider clock)
    {
        _context = context;
        _audit = audit;
        _commit = commit;
        _clock = clock;
    }

    public Task<IReadOnlyList<OperatorDeadLetterDto>> ListAsync(int take, CancellationToken cancellationToken) =>
        ReadAsync(take, null, cancellationToken);

    private async Task<IReadOnlyList<OperatorDeadLetterDto>> ReadAsync(int take, Guid? id, CancellationToken cancellationToken)
    {
        var rows = await _context.Database
            .SqlQuery<DeadLetterRow>($"SELECT id, event_id, account_id, workspace_id, message_name, source_context, retry_count, max_retries, last_error_code, error_message, created_at, updated_at FROM operators.dead_letters({take}, {id})")
            .ToListAsync(cancellationToken);
        return rows.Select(ToDto).ToList();
    }

    public Task<OperatorDeadLetterDto> RequeueAsync(Guid id, string? reason, CancellationToken cancellationToken) =>
        ChangeAsync(id, reason, "outbox.requeue", "requeue", cancellationToken);

    public Task<OperatorDeadLetterDto> DiscardAsync(Guid id, string? reason, CancellationToken cancellationToken) =>
        ChangeAsync(id, reason, "outbox.discard", "discard", cancellationToken);

    private async Task<OperatorDeadLetterDto> ChangeAsync(Guid id, string? reason, string auditAction, string action, CancellationToken cancellationToken)
    {
        var before = (await ReadAsync(1, id, cancellationToken)).FirstOrDefault()
            ?? throw new NotFoundException("OutboxDeadLetter", id);
        var requeue = action == "requeue";
        var now = _clock.UtcNow;

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var changed = await _context.Database
            .SqlQuery<int>($"SELECT operators.settle_dead_letter({id}, {action}, {now}) AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (changed != 1)
        {
            // Another operator settled it between the read and the write. Nothing is written.
            throw new NotFoundException("OutboxDeadLetter", id);
        }

        // The audit trail validates the reason (required, at most 500 characters) and throws, which rolls the change back.
        _audit.Record(new OperatorAuditRecord(
            auditAction, "outbox-message", id, before.AccountId, reason ?? string.Empty,
            new { status = "Failed", retryCount = before.RetryCount, errorCode = before.ErrorCode },
            requeue
                ? new { status = "Pending", retryCount = 0, errorCode = (string?)null }
                : new { status = "Processed", retryCount = before.RetryCount, errorCode = (string?)DiscardedErrorCode }));
        await _commit.CommitAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return before with
        {
            RetryCount = requeue ? 0 : before.RetryCount,
            ErrorCode = requeue ? null : DiscardedErrorCode,
            Error = requeue ? null : before.Error,
            UpdatedAt = now,
        };
    }

    // A producer wrote the failure text; the operator reads it with secrets masked and cut to a bounded length.
    private static OperatorDeadLetterDto ToDto(DeadLetterRow r) => new(
        r.Id, r.EventId, r.AccountId, r.WorkspaceId, r.MessageName, r.SourceContext, r.RetryCount, r.MaxRetries,
        r.LastErrorCode, OutboxErrorText.ForOperator(r.ErrorMessage), r.CreatedAt, r.UpdatedAt);

    private sealed class DeadLetterRow
    {
        public Guid Id { get; set; }
        public Guid EventId { get; set; }
        public Guid? AccountId { get; set; }
        public Guid? WorkspaceId { get; set; }
        public string MessageName { get; set; } = "";
        public string SourceContext { get; set; } = "";
        public int RetryCount { get; set; }
        public int MaxRetries { get; set; }
        public string? LastErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? UpdatedAt { get; set; }
    }
}
