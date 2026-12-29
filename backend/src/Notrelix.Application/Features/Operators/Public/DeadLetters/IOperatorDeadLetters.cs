namespace Notrelix.Application.Features.Operators.Public.DeadLetters;

/// <summary>
/// One dead-lettered outbox message as the platform operator reads it: metadata and the masked failure text, never the
/// payload. A dead letter is a message whose retry budget is spent; no dispatcher claims it again.
/// </summary>
public sealed record OperatorDeadLetterDto(
    Guid Id,
    Guid EventId,
    Guid? AccountId,
    Guid? WorkspaceId,
    string MessageName,
    string SourceContext,
    int RetryCount,
    int MaxRetries,
    string? ErrorCode,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

/// <summary>
/// What the platform operator may do to dead letters (UC-PLT-H05): list them oldest first, requeue one, or discard one
/// with a reason. Every change is audited with the reason and the state before and after in the same transaction. The
/// operator never reads a payload, and a message that is not a dead letter (any more) answers NotFound.
/// </summary>
public interface IOperatorDeadLetters
{
    Task<IReadOnlyList<OperatorDeadLetterDto>> ListAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// Gives the message a fresh retry budget. It keeps its event id, so a consumer that already took the effect finds it
    /// in its dedup record and does not repeat it.
    /// </summary>
    Task<OperatorDeadLetterDto> RequeueAsync(Guid id, string? reason, CancellationToken cancellationToken);

    /// <summary>
    /// Settles the message without delivering it. The row is kept as evidence (status Processed, error code
    /// <c>OperatorDiscarded</c>), and an ordered stream it blocked is released.
    /// </summary>
    Task<OperatorDeadLetterDto> DiscardAsync(Guid id, string? reason, CancellationToken cancellationToken);
}
