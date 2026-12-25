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
/// exception said, which can carry a bearer token, a password in a JSON body or a URL, or a secret in a URL query.
/// Those values are masked and the text is cut to a bounded length.
/// </summary>
/// <remarks>
/// The expressions are non-backtracking, so the time grows with the length of the text and never faster: there is no
/// time limit that a slow machine or a long run of spaces could go over.
/// </remarks>
public static class OutboxErrorText
{
    public const int MaxLength = 500;
    public const string Mask = "[redacted]";

    private const System.Text.RegularExpressions.RegexOptions Linear =
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.NonBacktracking;

    /// <summary>What stands before a secret, up to its first character: "Bearer ", "accessToken=", "\"password\": \"".</summary>
    private static readonly System.Text.RegularExpressions.Regex Names = new(
        @"\bBearer\s+|\bauthorization[\\""']*\s*[=:]\s*[\\""']*Basic\s+|\b[\w-]*(?:token|secret|password|passwd|pwd|api[_-]?key|signature|sig|authorization)[\\""']*\s*[=:]\s*[\\""']*",
        Linear, System.Text.RegularExpressions.Regex.InfiniteMatchTimeout);

    /// <summary>The user and password of a URL, up to the last "@" before the path: a password can hold an unescaped one.</summary>
    private static readonly System.Text.RegularExpressions.Regex UrlCredentials = new(
        @"://[^\s/?#""']+@", Linear, System.Text.RegularExpressions.Regex.InfiniteMatchTimeout);

    public static string? ForOperator(string? error)
    {
        if (string.IsNullOrEmpty(error)) return error;
        // Mask first, then cut: a secret that straddles the cut must not survive as a prefix.
        var text = UrlCredentials.Replace(MaskNamedValues(error), $"://{Mask}@");
        return text.Length > MaxLength ? text[..MaxLength] + "…" : text;
    }

    private static string MaskNamedValues(string error)
    {
        var shown = new System.Text.StringBuilder(error.Length);
        var done = 0;
        foreach (var name in Names.EnumerateMatches(error))
        {
            // A value can itself hold a name ("Authorization: Bearer ..."), so the next name may end inside the last value.
            var start = Math.Max(done, name.Index + name.Length);
            var quoted = start > done && error[start - 1] is '"' or '\'';
            var end = quoted ? EndOfQuotedValue(error, start) : EndOfValue(error, start);
            if (end == start) continue;

            shown.Append(error, done, start - done).Append(Mask);
            done = end;
        }

        return shown.Append(error, done, error.Length - done).ToString();
    }

    private static int EndOfValue(string error, int start)
    {
        var end = start;
        while (end < error.Length && !char.IsWhiteSpace(error[end]) && error[end] is not ('&' or ';' or ',' or '"' or '\'')) end++;
        return end;
    }

    /// <summary>
    /// The closing quote is the next one that is escaped as often as the opening one, so a quote inside the value does
    /// not end it. A value that is never closed goes on to the end of the text.
    /// </summary>
    private static int EndOfQuotedValue(string error, int start)
    {
        var quote = error[start - 1];
        var escapes = BackslashesBefore(error, start - 1);
        for (var end = start; end < error.Length; end++)
        {
            if (error[end] == quote && BackslashesBefore(error, end) == escapes) return end;
        }

        return error.Length;
    }

    private static int BackslashesBefore(string error, int index)
    {
        var first = index;
        while (first > 0 && error[first - 1] == '\\') first--;
        return index - first;
    }
}
