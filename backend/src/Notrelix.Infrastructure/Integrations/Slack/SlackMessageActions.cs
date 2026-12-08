using Notrelix.Application.Features.Integrations.Public.SlackMessaging;
using System.Net.Http.Headers;
using System.Text.Json;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Automation.Ports;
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
    internal const string ChatWriteScope = "chat:write";

    /// <summary>The most times a rate-limited message is tried again before the step is failed.</summary>
    internal const int MaxAttempts = 5;

    private static readonly HashSet<string> GrantRefusedErrors =
        ["invalid_auth", "token_revoked", "token_expired", "not_authed", "account_inactive"];

    private static readonly HashSet<string> UnknownErrors =
        ["internal_error", "service_unavailable", "fatal_error", "request_timeout"];

    private readonly ApplicationDbContext _db;
    private readonly IIntegrationSecretStore _secrets;
    private readonly IIntegrationExecutionPrincipal _principal;
    private readonly IAccountStatusFacts _accountStatus;
    private readonly HttpClient _http;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<SlackMessageActions> _logger;

    public SlackMessageActions(
        ApplicationDbContext db,
        IIntegrationSecretStore secrets,
        IIntegrationExecutionPrincipal principal,
        IAccountStatusFacts accountStatus,
        HttpClient http,
        IDateTimeProvider clock,
        ILogger<SlackMessageActions> logger)
    {
        _db = db;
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
            return Settled(log);
        }

        if (!(await _accountStatus.GetAsync(request.AccountId, cancellationToken)).IsOperating())
            return await SkipAsync(log, OutboundDeliverySkipReason.AccountSuspended, SkipText.AccountReadOnly, cancellationToken);

        var connection = await _db.IntegrationConnections
            .Include(c => c.Scopes)
            .FirstOrDefaultAsync(c => c.Id == request.ConnectionId && c.WorkspaceId == request.WorkspaceId, cancellationToken);
        if (connection is null || connection.Provider != IntegrationProvider.Slack)
            return await SkipAsync(log, OutboundDeliverySkipReason.ConnectionMissing, SkipText.Missing, cancellationToken);
        if (connection.IsDeleted)
            return await SkipAsync(log, OutboundDeliverySkipReason.ConnectionDeleted, SkipText.Deleted, cancellationToken);
        if (connection.Status == IntegrationConnectionStatus.Revoked)
            return await SkipAsync(log, OutboundDeliverySkipReason.ConnectionRevoked, SkipText.Revoked, cancellationToken);
        if (connection.Status == IntegrationConnectionStatus.Paused)
            return await SkipAsync(log, OutboundDeliverySkipReason.ConnectionPaused, SkipText.Paused, cancellationToken);
        if (connection.Status == IntegrationConnectionStatus.Expired || connection.ExpiresAt <= now)
            return await SkipAsync(log, OutboundDeliverySkipReason.ConnectionExpired, SkipText.Expired, cancellationToken);
        if (connection.Status != IntegrationConnectionStatus.Active)
            return await SkipAsync(log, OutboundDeliverySkipReason.ConnectionNotActive, SkipText.NotActive, cancellationToken);

        var runAs = await _principal.ResolveAsync(request.WorkspaceId, connection.Id, cancellationToken);
        if (!runAs.Succeeded)
        {
            var reason = runAs.TypedErrors[0].Code == IntegrationExecutionPrincipal.ConnectorRemoved
                ? OutboundDeliverySkipReason.ConnectorRemoved
                : OutboundDeliverySkipReason.ConnectionRevoked;
            return await SkipAsync(log, reason, SkipText.Principal, cancellationToken);
        }

        if (!connection.Scopes.Any(s => s.Scope == ChatWriteScope))
        {
            log.RecordFailed(null, OutboundDeliveryFailureClass.ScopeMissing, now);
            await _db.SaveChangesAsync(cancellationToken);
            return new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, SkipText.ScopeMissing);
        }

        var token = await AccessTokenAsync(connection, cancellationToken);
        if (token is null)
        {
            log.RecordFailed(null, OutboundDeliveryFailureClass.GrantRefused, now);
            await _db.SaveChangesAsync(cancellationToken);
            return new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, SkipText.NoToken);
        }

        if (log.AttemptCount >= MaxAttempts)
        {
            log.RecordFailed(null, OutboundDeliveryFailureClass.RateLimited, now);
            await _db.SaveChangesAsync(cancellationToken);
            return new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, SkipText.RateLimitedOut);
        }

        // The attempt is recorded before the call: a crash during the call leaves it on record.
        log.StartAttempt(log.AttemptCount + 1, now);
        await _db.SaveChangesAsync(cancellationToken);

        return await SendAsync(connection, log, request, token, cancellationToken);
    }

    private async Task<N8nWebhookDispatchResult> SendAsync(
        IntegrationConnection connection,
        OutboundDeliveryLogEntry log,
        SlackMessageRequest request,
        string token,
        CancellationToken cancellationToken)
    {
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
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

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
            return await UnknownAsync(connection, log, null, "Slack did not answer in time; the outcome is unknown and the message is not sent again.", cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            return await UnknownAsync(connection, log, null, "Slack could not be reached cleanly; the outcome is unknown and the message is not sent again.", cancellationToken);
        }

        using (document)
        {
            if (status == 429)
                return await RetryAsync(log, status, cancellationToken);

            if (status >= 500)
                return await UnknownAsync(connection, log, status, "Slack failed on its side; the outcome is unknown and the message is not sent again.", cancellationToken);

            if (document is null)
                return await RejectAsync(connection, log, status, "Slack refused the message.", cancellationToken);

            var root = document.RootElement;
            if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
            {
                log.RecordDelivered(status, _clock.UtcNow);
                connection.RecordSuccess(_clock.UtcNow);
                await _db.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("Slack message for operation {OperationId} was posted", log.Id);
                return new N8nWebhookDispatchResult(N8nWebhookOutcome.Succeeded, null);
            }

            var error = root.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
            if (error == "ratelimited")
                return await RetryAsync(log, status, cancellationToken);
            if (error is not null && GrantRefusedErrors.Contains(error))
            {
                connection.RecordFailure(SkipText.Grant, _clock.UtcNow);
                log.RecordFailed(status, OutboundDeliveryFailureClass.GrantRefused, _clock.UtcNow);
                await _db.SaveChangesAsync(cancellationToken);
                return new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, SkipText.Grant);
            }
            if (error is not null && UnknownErrors.Contains(error))
                return await UnknownAsync(connection, log, status, "Slack could not confirm the message; the outcome is unknown and the message is not sent again.", cancellationToken);

            return await RejectAsync(connection, log, status, $"Slack did not post the message ({error ?? "no reason given"}).", cancellationToken);
        }
    }

    private async Task<N8nWebhookDispatchResult> RetryAsync(OutboundDeliveryLogEntry log, int status, CancellationToken cancellationToken)
    {
        // Slack rate-limited the request, so it was not processed: another attempt under the same identity is safe.
        log.RecordRetrying(status, OutboundDeliveryFailureClass.RateLimited, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return new N8nWebhookDispatchResult(N8nWebhookOutcome.RetryableFailure, SkipText.RateLimited);
    }

    private async Task<N8nWebhookDispatchResult> UnknownAsync(
        IntegrationConnection connection, OutboundDeliveryLogEntry log, int? status, string text, CancellationToken cancellationToken)
    {
        log.RecordFailed(status, OutboundDeliveryFailureClass.OutcomeUnknown, _clock.UtcNow);
        connection.RecordFailure(text, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return new N8nWebhookDispatchResult(N8nWebhookOutcome.UnknownOutcome, text);
    }

    private async Task<N8nWebhookDispatchResult> RejectAsync(
        IntegrationConnection connection, OutboundDeliveryLogEntry log, int status, string text, CancellationToken cancellationToken)
    {
        log.RecordFailed(status, OutboundDeliveryFailureClass.ReceiverRejected, _clock.UtcNow);
        connection.RecordFailure(text, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken);
        return new N8nWebhookDispatchResult(N8nWebhookOutcome.TerminalFailure, text);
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
        if (connection is null) return "The Slack connection is not in this workspace.";
        if (connection.Status != IntegrationConnectionStatus.Active) return "The Slack connection is not active; reconnect it or choose another.";
        if (connection.ExpiresAt <= _clock.UtcNow) return "The Slack connection has expired; reconnect it or choose another.";
        if (!connection.Scopes.Any(s => s.Scope == SlackMessageActions.ChatWriteScope))
            return "The Slack connection was not granted chat:write; reconnect it to grant it.";
        return null;
    }
}
