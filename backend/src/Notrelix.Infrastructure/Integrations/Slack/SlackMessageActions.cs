using Notrelix.Domain.Automation;
using Notrelix.Application.Features.Integrations.Public.SlackMessaging;
using System.Net.Http.Headers;
using System.Text.Json;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Automation.Ports;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Execution;
using Notrelix.Application.Features.Integrations.Public.Commands;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Integrations.Slack;

/// <summary>
/// Posts one Automation message to Slack through a workspace Slack connection (UC-INT-F03). The request goes to the fixed
/// <c>chat.postMessage</c> address only; the channel and the text come from the rule, never a URL.
///
/// <list type="bullet">
///   <item>Idempotency: the delivery log row is keyed by the operation identity (the execution). A row that already settled is
///   answered from its recorded outcome and nothing is sent again. The row is saved as an attempt before the call, so a crash
///   during the call leaves an attempt on record.</item>
///   <item>Slack has no idempotency key for <c>chat.postMessage</c>. Only an answer that proves the message was not posted is
///   retried (rate limit, HTTP 429 or the <c>ratelimited</c> error). A timeout, a dropped answer, a 5xx or an unknown
///   <c>ok=false</c> error is an unknown outcome: it is recorded and never sent again.</item>
///   <item>Escaping: <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> in the text are escaped and <c>parse</c> is <c>none</c>, so user
///   text cannot create an <c>@channel</c>, <c>@here</c>, a user mention or a link.</item>
///   <item>Checks at send time: the connection is in the workspace, Active, a Slack connection, not past its token expiry, its
///   grant carries <c>chat:write</c>, and the connector who the message runs as still holds access. Anything else is skipped with
///   a reason and nothing is sent.</item>
///   <item>Never logged or stored: the token, the message text and the response body. Only the status and the outcome are logged.</item>
/// </list>
/// </summary>
internal sealed class SlackMessageActions : ISlackMessageActions
{
    /// <summary>The only address a message is posted to. It is not configurable.</summary>
    internal const string PostMessageUrl = "https://slack.com/api/chat.postMessage";

    internal const string EventType = "automation.slack_message";

    /// <summary>The most times a rate-limited message is tried again before the step is failed.</summary>
    internal const int MaxAttempts = 5;

    private static readonly HashSet<string> GrantRefusedErrors =
        ["invalid_auth", "token_revoked", "token_expired", "not_authed", "account_inactive"];

    private static readonly HashSet<string> UnknownErrors =
        ["internal_error", "service_unavailable", "fatal_error", "request_timeout"];

    private readonly ApplicationDbContext _db;
    private readonly IRlsSessionContext _rls;
    private readonly IIntegrationSecretStore _secrets;
    private readonly IIntegrationExecutionPrincipal _principal;
    private readonly IAccountStatusFacts _accountStatus;
    private readonly HttpClient _http;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<SlackMessageActions> _logger;

    public SlackMessageActions(
        ApplicationDbContext db,
        IRlsSessionContext rls,
        IIntegrationSecretStore secrets,
        IIntegrationExecutionPrincipal principal,
        IAccountStatusFacts accountStatus,
        HttpClient http,
        IDateTimeProvider clock,
        ILogger<SlackMessageActions> logger)
    {
        _db = db;
        _rls = rls;
        _secrets = secrets;
        _principal = principal;
        _accountStatus = accountStatus;
        _http = http;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>The text as Slack must receive it so that no markup, mention or link is created from user content.</summary>
    internal static string EscapeForSlack(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);

    public async Task<N8nWebhookDispatchResult> PostMessageAsync(SlackMessageRequest request, CancellationToken cancellationToken)
    {
        var prepared = await InScopeAsync(() => PrepareAsync(request, cancellationToken), cancellationToken);
        if (prepared.Settled is { } settled) return settled;

        // The provider call holds no transaction: it is between the scoped prepare and the scoped settle.
        var answer = await SendAsync(prepared, cancellationToken);

        return await InScopeAsync(() => SettleAsync(prepared, answer, cancellationToken), cancellationToken);
    }

    public async Task<N8nWebhookDispatchResult?> ReconcileAsync(Guid workspaceId, Guid operationId, CancellationToken cancellationToken)
    {
        var log = await _db.OutboundDeliveryLog.FirstOrDefaultAsync(
            d => d.Id == operationId && d.WorkspaceId == workspaceId, cancellationToken);
        if (log is null) return null;
        if (log.IsTerminal) return Settled(log);
        if (log.Status == OutboundDeliveryStatus.Retrying)
        {
            // Slack answered with a rate limit, so it did not post the message.
            log.RecordFailed(log.ResponseStatusCode, OutboundDeliveryFailureClass.RateLimited, _clock.UtcNow);
            return new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, SkipText.RateLimitedOut);
        }

        return Interrupted(log);
    }

    /// <summary>An attempt is on record and no outcome followed: Slack may have posted the message, so it is never sent again.</summary>
    private N8nWebhookDispatchResult Interrupted(OutboundDeliveryLogEntry log)
    {
        log.RecordFailed(null, OutboundDeliveryFailureClass.OutcomeUnknown, _clock.UtcNow);
        return new N8nWebhookDispatchResult(N8nWebhookOutcome.UnknownOutcome, SkipText.Interrupted);
    }

    /// <summary>
    /// Runs one database phase in its own transaction with the tenant scope applied, and commits it. The session settings
    /// are transaction-local, so every phase applies them again. Without a relational provider (unit tests) the phase runs as is.
    /// </summary>
    private async Task<T> InScopeAsync<T>(Func<Task<T>> phase, CancellationToken cancellationToken)
    {
        if (!_db.Database.IsRelational()) return await phase();

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);
        var result = await phase();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<Prepared> PrepareAsync(SlackMessageRequest request, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var log = await _db.OutboundDeliveryLog.FirstOrDefaultAsync(
            d => d.Id == request.OperationId && d.WorkspaceId == request.WorkspaceId, cancellationToken);
        if (log is null)
        {
            log = OutboundDeliveryLogEntry.Create(
                request.OperationId, request.AccountId, request.WorkspaceId, request.ConnectionId, EventType, now);
            _db.OutboundDeliveryLog.Add(log);
        }
        else if (log.IsTerminal)
        {
            // Replayed: the recorded outcome answers, and nothing is posted again.
            return Prepared.Done(Settled(log));
        }
        else if (log.Status == OutboundDeliveryStatus.Pending && log.AttemptCount >= 1)
        {
            var interrupted = Interrupted(log);
            await _db.SaveChangesAsync(cancellationToken);
            return Prepared.Done(interrupted);
        }

        if (!(await _accountStatus.GetAsync(request.AccountId, cancellationToken)).IsOperating())
            return Prepared.Done(await SkipAsync(log, OutboundDeliverySkipReason.AccountSuspended, SkipText.AccountReadOnly, cancellationToken));

        var connection = await _db.IntegrationConnections
            .Include(c => c.Scopes)
            .FirstOrDefaultAsync(c => c.Id == request.ConnectionId && c.WorkspaceId == request.WorkspaceId, cancellationToken);
        if (connection is null || connection.Provider != IntegrationProvider.Slack)
            return Prepared.Done(await SkipAsync(log, OutboundDeliverySkipReason.ConnectionMissing, SkipText.Missing, cancellationToken));
        if (connection.IsDeleted)
            return Prepared.Done(await SkipAsync(log, OutboundDeliverySkipReason.ConnectionDeleted, SkipText.Deleted, cancellationToken));
        if (connection.Status == IntegrationConnectionStatus.Revoked)
            return Prepared.Done(await SkipAsync(log, OutboundDeliverySkipReason.ConnectionRevoked, SkipText.Revoked, cancellationToken));
        if (connection.Status == IntegrationConnectionStatus.Paused)
            return Prepared.Done(await SkipAsync(log, OutboundDeliverySkipReason.ConnectionPaused, SkipText.Paused, cancellationToken));
        if (connection.Status == IntegrationConnectionStatus.Expired || connection.ExpiresAt <= now)
            return Prepared.Done(await SkipAsync(log, OutboundDeliverySkipReason.ConnectionExpired, SkipText.Expired, cancellationToken));
        if (connection.Status != IntegrationConnectionStatus.Active)
            return Prepared.Done(await SkipAsync(log, OutboundDeliverySkipReason.ConnectionNotActive, SkipText.NotActive, cancellationToken));

        var runAs = await _principal.ResolveAsync(request.WorkspaceId, connection.Id, cancellationToken);
        if (!runAs.Succeeded)
        {
            var reason = runAs.TypedErrors[0].Code == IntegrationExecutionPrincipal.ConnectorRemoved
                ? OutboundDeliverySkipReason.ConnectorRemoved
                : OutboundDeliverySkipReason.ConnectionRevoked;
            return Prepared.Done(await SkipAsync(log, reason, SkipText.Principal, cancellationToken));
        }

        if (!IntegrationPermissions.Granted(connection, IntegrationPermissions.SendMessages))
        {
            log.RecordFailed(null, OutboundDeliveryFailureClass.ScopeMissing, now);
            await _db.SaveChangesAsync(cancellationToken);
            return Prepared.Done(new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, SkipText.ScopeMissing));
        }

        var token = await AccessTokenAsync(connection, cancellationToken);
        if (token is null)
        {
            log.RecordFailed(null, OutboundDeliveryFailureClass.GrantRefused, now);
            await _db.SaveChangesAsync(cancellationToken);
            return Prepared.Done(new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, SkipText.NoToken));
        }

        if (log.AttemptCount >= MaxAttempts)
        {
            log.RecordFailed(null, OutboundDeliveryFailureClass.RateLimited, now);
            await _db.SaveChangesAsync(cancellationToken);
            return Prepared.Done(new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, SkipText.RateLimitedOut));
        }

        // The attempt is recorded and committed before the call: a crash during the call leaves it on record.
        log.StartAttempt(log.AttemptCount + 1, now);
        await _db.SaveChangesAsync(cancellationToken);
        return Prepared.Send(request, token);
    }

    /// <summary>The provider call. Makes no database access, so it runs with no transaction held.</summary>
    private async Task<SlackAnswer> SendAsync(Prepared prepared, CancellationToken cancellationToken)
    {
        var request = prepared.Request!;
        var channel = request.Channel.TrimStart('#');
        var body = JsonSerializer.Serialize(new
        {
            channel,
            text = EscapeForSlack(request.Text),
            parse = "none",
            link_names = false,
            unfurl_links = false,
            unfurl_media = false,
        });

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, PostMessageUrl)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", prepared.Token!);

        int status;
        JsonDocument? document = null;
        try
        {
            using var response = await _http.SendAsync(httpRequest, cancellationToken);
            status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode)
            {
                var text = await response.Content.ReadAsStringAsync(cancellationToken);
                document = JsonDocument.Parse(text);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new SlackAnswer(SlackAnswerKind.Unknown, null, "Slack did not answer in time; the outcome is unknown and the message is not sent again.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            return new SlackAnswer(SlackAnswerKind.Unknown, null, "Slack could not be reached cleanly; the outcome is unknown and the message is not sent again.");
        }

        using (document)
        {
            if (status == 429) return new SlackAnswer(SlackAnswerKind.Retry, status, SkipText.RateLimited);
            if (status >= 500)
                return new SlackAnswer(SlackAnswerKind.Unknown, status, "Slack failed on its side; the outcome is unknown and the message is not sent again.");
            if (document is null) return new SlackAnswer(SlackAnswerKind.Reject, status, "Slack refused the message.");

            var root = document.RootElement;
            if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
                return new SlackAnswer(SlackAnswerKind.Delivered, status, null);

            var error = root.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
            if (error == "ratelimited") return new SlackAnswer(SlackAnswerKind.Retry, status, SkipText.RateLimited);
            if (error is not null && GrantRefusedErrors.Contains(error)) return new SlackAnswer(SlackAnswerKind.Grant, status, SkipText.Grant);
            if (error is not null && UnknownErrors.Contains(error))
                return new SlackAnswer(SlackAnswerKind.Unknown, status, "Slack could not confirm the message; the outcome is unknown and the message is not sent again.");
            return new SlackAnswer(SlackAnswerKind.Reject, status, $"Slack did not post the message ({error ?? "no reason given"}).");
        }
    }

    /// <summary>Records the answer on the delivery log and the connection, in its own scoped transaction.</summary>
    private async Task<N8nWebhookDispatchResult> SettleAsync(Prepared prepared, SlackAnswer answer, CancellationToken cancellationToken)
    {
        var request = prepared.Request!;
        var now = _clock.UtcNow;
        var log = await _db.OutboundDeliveryLog.FirstAsync(
            d => d.Id == request.OperationId && d.WorkspaceId == request.WorkspaceId, cancellationToken);
        var connection = await _db.IntegrationConnections.FirstOrDefaultAsync(
            c => c.Id == request.ConnectionId && c.WorkspaceId == request.WorkspaceId, cancellationToken);

        switch (answer.Kind)
        {
            case SlackAnswerKind.Delivered:
                log.RecordDelivered(answer.Status!.Value, now);
                connection?.RecordSuccess(now);
                await _db.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("Slack message for operation {OperationId} was posted", log.Id);
                return new N8nWebhookDispatchResult(N8nWebhookOutcome.Succeeded, null);

            case SlackAnswerKind.Retry:
                // Slack rate-limited the request, so it was not processed: another attempt under the same identity is safe.
                log.RecordRetrying(answer.Status, OutboundDeliveryFailureClass.RateLimited, now);
                await _db.SaveChangesAsync(cancellationToken);
                return new N8nWebhookDispatchResult(N8nWebhookOutcome.RetryableFailure, answer.Text);

            case SlackAnswerKind.Unknown:
                log.RecordFailed(answer.Status, OutboundDeliveryFailureClass.OutcomeUnknown, now);
                connection?.RecordFailure(answer.Text!, now);
                await _db.SaveChangesAsync(cancellationToken);
                return new N8nWebhookDispatchResult(N8nWebhookOutcome.UnknownOutcome, answer.Text);

            case SlackAnswerKind.Grant:
                connection?.RecordFailure(SkipText.Grant, now);
                log.RecordFailed(answer.Status, OutboundDeliveryFailureClass.GrantRefused, now);
                await _db.SaveChangesAsync(cancellationToken);
                return new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, answer.Text);

            default:
                log.RecordFailed(answer.Status, OutboundDeliveryFailureClass.ReceiverRejected, now);
                connection?.RecordFailure(answer.Text!, now);
                await _db.SaveChangesAsync(cancellationToken);
                return new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, answer.Text);
        }
    }

    private async Task<N8nWebhookDispatchResult> SkipAsync(
        OutboundDeliveryLogEntry log, OutboundDeliverySkipReason reason, string text, CancellationToken cancellationToken)
    {
        log.RecordSkipped(reason, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogDebug("Slack message for operation {OperationId} skipped: {Reason}", log.Id, reason.Code());
        return new N8nWebhookDispatchResult(N8nWebhookOutcome.Skipped, text);
    }

    private static N8nWebhookDispatchResult Settled(OutboundDeliveryLogEntry log) => log.Status switch
    {
        OutboundDeliveryStatus.Sent => new N8nWebhookDispatchResult(N8nWebhookOutcome.Succeeded, null),
        OutboundDeliveryStatus.Skipped => new N8nWebhookDispatchResult(N8nWebhookOutcome.Skipped, SkipText.Replayed),
        _ when log.FailureClass == OutboundDeliveryFailureClass.OutcomeUnknown
            => new N8nWebhookDispatchResult(N8nWebhookOutcome.UnknownOutcome, SkipText.Replayed),
        _ => new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, SkipText.Replayed),
    };

    /// <summary>What the prepare phase hands to the send: either the settled answer, or the message and its token (never logged).</summary>
    private sealed class Prepared
    {
        public N8nWebhookDispatchResult? Settled { get; private init; }
        public SlackMessageRequest? Request { get; private init; }
        public string? Token { get; private init; }

        public static Prepared Done(N8nWebhookDispatchResult settled) => new() { Settled = settled };
        public static Prepared Send(SlackMessageRequest request, string token) => new() { Request = request, Token = token };

        public override string ToString() => "slack send (token withheld)";
    }

    private enum SlackAnswerKind { Delivered, Retry, Unknown, Reject, Grant }

    private sealed record SlackAnswer(SlackAnswerKind Kind, int? Status, string? Text);

    private async Task<string?> AccessTokenAsync(IntegrationConnection connection, CancellationToken cancellationToken)
    {
        var reference = await _db.IntegrationSecretVersions
            .Where(v => v.ConnectionId == connection.Id && v.Version == connection.CurrentSecretVersion)
            .Select(v => v.SecretReference)
            .FirstOrDefaultAsync(cancellationToken);
        if (reference is null) return null;

        var tokenSet = await _secrets.ReadAsync(reference.Value, cancellationToken);
        if (string.IsNullOrEmpty(tokenSet)) return null;

        using var document = JsonDocument.Parse(tokenSet);
        return document.RootElement.TryGetProperty("accessToken", out var token) && token.ValueKind == JsonValueKind.String
            ? token.GetString()
            : null;
    }

    /// <summary>Fixed texts only: they are shown on the run and never carry a token, a body or the message.</summary>
    private static class SkipText
    {
        public const string AccountReadOnly = "The account is read-only, so the Slack message was not sent.";
        public const string Missing = "The Slack connection is not in this workspace, so the message was not sent.";
        public const string Deleted = "The Slack connection was removed, so the message was not sent.";
        public const string Revoked = "The Slack connection was disconnected, so the message was not sent.";
        public const string Paused = "The Slack connection is paused, so the message was not sent.";
        public const string Expired = "The Slack connection has expired, so the message was not sent. Reconnect Slack.";
        public const string NotActive = "The Slack connection needs attention, so the message was not sent.";
        public const string Principal = "The person who connected Slack no longer has access, so the message was not sent.";
        public const string ScopeMissing = "The Slack connection was not granted chat:write, so the message was not posted. Reconnect Slack to grant it.";
        public const string NoToken = "The Slack connection has no usable token, so the message was not sent. Reconnect Slack.";
        public const string Grant = "Slack refused the connection's grant, so the message was not posted. Reconnect Slack.";
        public const string RateLimited = "Slack rate-limited the message; it will be tried again.";
        public const string RateLimitedOut = "Slack kept rate-limiting the message, so it was not posted.";
        public const string Replayed = "This Slack message was already settled; it is not sent again.";
        public const string Interrupted = "An earlier attempt to post this Slack message was interrupted; its outcome is unknown and it is not sent again.";
    }
}

/// <summary>Whether the Slack connection the rule names can post now (save-time check; the send checks again).</summary>
internal sealed class AutomationSlackConnectionCheck : IAutomationSlackConnectionCheck
{
    private readonly ApplicationDbContext _db;
    private readonly IDateTimeProvider _clock;

    public AutomationSlackConnectionCheck(ApplicationDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<string?> CheckUsableAsync(Guid workspaceId, Guid connectionId, CancellationToken cancellationToken)
    {
        var connection = await _db.IntegrationConnections
            .AsNoTracking()
            .Include(c => c.Scopes)
            .FirstOrDefaultAsync(c => c.Id == connectionId && c.WorkspaceId == workspaceId && c.Provider == IntegrationProvider.Slack, cancellationToken);
        if (connection is null) return AutomationRuleCodes.Automation_Action_SlackConnectionNotFound;
        if (connection.Status != IntegrationConnectionStatus.Active) return AutomationRuleCodes.Automation_Action_SlackConnectionNotActive;
        if (connection.ExpiresAt <= _clock.UtcNow) return AutomationRuleCodes.Automation_Action_SlackConnectionExpired;
        if (!IntegrationPermissions.Granted(connection, IntegrationPermissions.SendMessages))
            return AutomationRuleCodes.Automation_Action_SlackConnectionNotGranted;
        return null;
    }
}
