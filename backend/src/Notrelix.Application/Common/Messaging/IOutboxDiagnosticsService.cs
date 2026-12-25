namespace Notrelix.Application.Common.Messaging;

/// <summary>Operator reads are bounded: a requested limit is clamped to 1 to 200 (Lead decision L9, UC-GOV-H11).</summary>
public static class OutboxDiagnosticsLimits
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public static int Clamp(int limit) => Math.Clamp(limit, 1, MaxLimit);
}

public interface IOutboxDiagnosticsService
{
    Task<OutboxStatsResult> GetStatsAsync(CancellationToken cancellationToken = default);
    Task<List<OutboxMessageResult>> GetPendingAsync(int limit = 50, CancellationToken cancellationToken = default);
    Task<List<OutboxMessageResult>> GetFailedAsync(int limit = 50, CancellationToken cancellationToken = default);
    Task<OutboxMessageDetailResult?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
}

public sealed record OutboxStatsResult(
    int Total,
    Dictionary<string, int> ByStatus,
    DateTimeOffset? OldestPending);

public sealed record OutboxMessageResult(
    Guid Id,
    string MessageName,
    string MessageType,
    string Status,
    int RetryCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? ProcessingStartedAt,
    Guid? WorkspaceId);

/// <remarks>
/// Metadata only. The message payload is never part of this result (Lead decision L9: operator reads return
/// no payload), so a payload body or a payload-derived secret cannot reach the operator through this route.
/// </remarks>
public sealed record OutboxMessageDetailResult(
    Guid Id,
    Guid EventId,
    Guid? SourceEventId,
    string MessageName,
    int? SchemaVersion,
    string MessageType,
    int? EventVersion,
    string Status,
    int RetryCount,
    int? MaxRetries,
    DateTimeOffset CreatedAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? ProcessingStartedAt,
    DateTimeOffset? ProcessedAt,
    string? Error,
    Guid? WorkspaceId,
    Guid? ActorUserId,
    string? CorrelationId,
    string? CausationId);

/// <summary>
/// The failure text of an outbox message as an operator may read it (UC-GOV-H12): a producer writes whatever its
/// exception said, which can carry a bearer token, a password or a secret in a URL query. Those values are masked
/// and the text is cut to a bounded length.
/// </summary>
public static class OutboxErrorText
{
    public const int MaxLength = 500;
    public const string Mask = "[redacted]";

    /// <summary>
    /// What stands before a secret. Non-backtracking, so the time grows with the length of the text and never faster:
    /// there is no time limit that a slow machine or a long run of spaces could go over. It cannot look behind, so it
    /// finds the name and <see cref="Mask"/> replaces the value that follows.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex Names = new(
        @"\b(?:Bearer\s+|(?:token|access_token|refresh_token|secret|client_secret|password|passwd|pwd|api[_-]?key|signature|sig|authorization)\s*[=:]\s*)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.NonBacktracking,
        System.Text.RegularExpressions.Regex.InfiniteMatchTimeout);

    public static string? ForOperator(string? error)
    {
        if (string.IsNullOrEmpty(error)) return error;
        // Mask first, then cut: a secret that straddles the cut must not survive as a prefix.
        var text = MaskSecrets(error);
        return text.Length > MaxLength ? text[..MaxLength] + "…" : text;
    }

    private static string MaskSecrets(string error)
    {
        var shown = new System.Text.StringBuilder(error.Length);
        var done = 0;
        foreach (var name in Names.EnumerateMatches(error))
        {
            // A value can itself hold a name ("Authorization: Bearer ..."), so the next name may end inside the last value.
            var start = Math.Max(done, name.Index + name.Length);
            var end = start;
            while (end < error.Length && !EndsValue(error[end])) end++;
            if (end == start) continue;

            shown.Append(error, done, start - done).Append(Mask);
            done = end;
        }

        return shown.Append(error, done, error.Length - done).ToString();
    }

    private static bool EndsValue(char c) => char.IsWhiteSpace(c) || c is '&' or ';' or ',' or '"' or '\'';
}
