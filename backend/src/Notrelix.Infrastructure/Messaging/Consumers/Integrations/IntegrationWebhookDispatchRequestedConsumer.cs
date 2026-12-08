using System.Text.Json;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Accounts.Public.Status;
using Notrelix.Application.Features.Integrations.Execution;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Integrations.Connections;

namespace Notrelix.Infrastructure.Messaging.Consumers.Integrations;

/// <summary>
/// Delivers one signed message to an outgoing webhook connection and records the outcome on it. The receive
/// pipeline has already restored the workspace tenant, so the connection and its secret are read under RLS.
///
/// <list type="bullet">
///   <item>2xx: the connection records a success (a failing connection is healthy again).</item>
///   <item>5xx, 408, 429, timeout, refused: the message is redelivered under the same delivery identity
///   (`X-Notrelix-Delivery`), so the receiver can ignore a repeat; once the attempts are used up the
///   connection records the failure and the message is done.</item>
///   <item>429 or 503 with a Retry-After: the delivery waits until that time, and the due sweep sends the same message again
///   then. No consumer slot is held while waiting, and the connection is not marked failed.</item>
///   <item>Any other answer or a refused address: the failure is recorded at once and the message is done.</item>
/// </list>
///
/// A revoked or deleted connection is a converged no-op; a paused one receives only a test delivery. A delivery runs as
/// the person who connected the webhook (<see cref="IIntegrationExecutionPrincipal"/>): when they have left the
/// workspace it is skipped and recorded with that reason, and nothing is sent.
/// </summary>
[OrderingNotApplicable("Each message is one independent delivery whose outcome is recorded on the connection; the receiver orders by the delivery identity.")]
public sealed class IntegrationWebhookDispatchRequestedConsumer : IConsumer<IntegrationWebhookDispatchRequestedV1>
{
    private readonly ApplicationDbContext _db;
    private readonly IIntegrationSecretStore _secrets;
    private readonly OutboundWebhookSender _sender;
    private readonly IDateTimeProvider _clock;
    private readonly IAccountStatusFacts _accountStatus;
    private readonly IIntegrationExecutionPrincipal _principal;
    private readonly ILogger<IntegrationWebhookDispatchRequestedConsumer> _logger;

    public IntegrationWebhookDispatchRequestedConsumer(
        ApplicationDbContext db,
        IIntegrationSecretStore secrets,
        OutboundWebhookSender sender,
        IDateTimeProvider clock,
        IAccountStatusFacts accountStatus,
        IIntegrationExecutionPrincipal principal,
        ILogger<IntegrationWebhookDispatchRequestedConsumer> logger)
    {
        _accountStatus = accountStatus;
        _principal = principal;
        _db = db;
        _secrets = secrets;
        _sender = sender;
        _clock = clock;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<IntegrationWebhookDispatchRequestedV1> context)
    {
        var message = context.Message;
        var ct = context.CancellationToken;
        var now = _clock.UtcNow;

        // The delivery log row is the delivery identity: a redelivery finds the same row and counts the next attempt.
        var log = await _db.OutboundDeliveryLog.FirstOrDefaultAsync(d =>
            d.Id == message.DeliveryId && d.ConnectionId == message.ConnectionId, ct);
        if (log is null)
        {
            log = OutboundDeliveryLogEntry.Create(
                message.DeliveryId, message.AccountIdValue, message.WorkspaceIdValue, message.ConnectionId, message.DeliveryType, now);
            _db.OutboundDeliveryLog.Add(log);
        }
        else if (log.IsTerminal)
        {
            // A settled delivery is never sent again, whatever message arrives for it.
            return;
        }

        var connection = await _db.IntegrationConnections.FirstOrDefaultAsync(c =>
            c.Id == message.ConnectionId
            && c.WorkspaceId == message.WorkspaceIdValue
            && c.Provider == IntegrationProvider.Webhook, ct);

        var isTest = message.DeliveryType == IntegrationWebhookDispatchRequestedV1.TestType;
        // A suspended or closed Account is read-only: nothing leaves it, a test delivery included.
        var skip = (await _accountStatus.GetAsync(message.AccountIdValue, ct)).IsOperating()
            ? SkipReasonFor(connection, isTest)
            : OutboundDeliverySkipReason.AccountSuspended;
        if (skip is null && !isTest)
        {
            var runAs = await _principal.ResolveAsync(message.WorkspaceIdValue, connection!.Id, ct);
            if (!runAs.Succeeded)
            {
                skip = runAs.TypedErrors[0].Code == IntegrationExecutionPrincipal.ConnectorRemoved
                    ? OutboundDeliverySkipReason.ConnectorRemoved
                    : OutboundDeliverySkipReason.ConnectionRevoked;
            }
        }

        if (skip is { } reason)
        {
            _logger.LogDebug("Webhook delivery {DeliveryId} skipped: {Reason}", message.DeliveryId, reason.Code());
            log.RecordSkipped(reason, now);
            await _db.SaveChangesAsync(ct);
            return;
        }

        var secretReference = await _db.IntegrationSecretVersions
            .Where(v => v.ConnectionId == connection!.Id && v.Version == connection.CurrentSecretVersion)
            .Select(v => v.SecretReference)
            .FirstOrDefaultAsync(ct);
        var secret = secretReference is null ? null : await _secrets.ReadAsync(secretReference.Value, ct);
        if (secret is null)
        {
            connection!.RecordFailure("The signing secret is missing.", now);
            log.RecordFailed(null, OutboundDeliveryFailureClass.SecretMissing, now);
            await _db.SaveChangesAsync(ct);
            return;
        }

        // Redeliveries already made: the in-process retries of this message, or the attempts a Retry-After wait
        // recorded on the row before the sweep sent it again. A rate-limit wait counts as an attempt toward the budget.
        var redeliveriesMade = Math.Max(context.GetRetryAttempt(), log.AttemptCount);
        log.StartAttempt(redeliveriesMade + 1, now);
        var body = JsonSerializer.Serialize(new
        {
            id = message.DeliveryId,
            type = message.DeliveryType,
            createdAt = message.OccurredAt,
            workspaceId = message.WorkspaceIdValue,
            data = ParseData(message.PayloadJson),
        });

        var result = await _sender.SendAsync(
            connection!.TargetUrl!, secret, message.DeliveryId, message.DeliveryType, body, now, ct);

        if (WebhookRedeliveryPolicy.ShouldRedeliver(redeliveriesMade, result.Outcome))
        {
            if (WebhookRedeliveryPolicy.WaitsForReceiver(result.StatusCode, result.RetryAfter))
            {
                // The receiver named its wait: nothing holds a consumer slot; the due sweep sends the message again.
                var at = _clock.UtcNow;
                var until = at + result.RetryAfter!.Value;
                log.RecordRetryAfter(
                    result.StatusCode!.Value, result.FailureClass!.Value, until,
                    message.PayloadJson ?? "{}", message.OccurredAt, at);
                connection!.RecordRateLimited(until, at);
                await _db.SaveChangesAsync(ct);
                return;
            }

            log.RecordRetrying(result.StatusCode, result.FailureClass!.Value, _clock.UtcNow);
            await _db.SaveChangesAsync(ct);
            throw new WebhookDispatchRetryableException(message.DeliveryId, result.Description);
        }

        if (result.Outcome == WebhookSendOutcome.Delivered)
        {
            connection.RecordSuccess(_clock.UtcNow);
            log.RecordDelivered(result.StatusCode!.Value, _clock.UtcNow);
        }
        else
        {
            // The budget is used up, or another attempt cannot help: the failure is recorded and visible.
            connection.RecordFailure(result.Description, _clock.UtcNow);
            log.RecordFailed(result.StatusCode, result.FailureClass ?? OutboundDeliveryFailureClass.ReceiverRejected, _clock.UtcNow);
        }

        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Why the delivery must not be sent, or null when the connection can receive it.</summary>
    private static OutboundDeliverySkipReason? SkipReasonFor(IntegrationConnection? connection, bool isTest)
    {
        if (connection is null || connection.TargetUrl is null) return OutboundDeliverySkipReason.ConnectionMissing;
        if (connection.IsDeleted) return OutboundDeliverySkipReason.ConnectionDeleted;
        if (connection.Status == IntegrationConnectionStatus.Revoked) return OutboundDeliverySkipReason.ConnectionRevoked;
        if (!connection.IsConfigurationUsable) return OutboundDeliverySkipReason.ConfigurationUnsupported;
        if (connection.Status == IntegrationConnectionStatus.Paused && !isTest) return OutboundDeliverySkipReason.ConnectionPaused;
        return null;
    }

    private static JsonElement ParseData(string? payloadJson)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson);
        return document.RootElement.Clone();
    }
}

/// <summary>Asks the delivery mechanism to redeliver the same delivery identity.</summary>
public sealed class WebhookDispatchRetryableException(Guid deliveryId, string description)
    : InvalidOperationException($"webhook delivery {deliveryId} will be retried: {description}");
