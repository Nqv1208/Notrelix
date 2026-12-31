using System.Text.Json;
using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Audit;

namespace Notrelix.Infrastructure.Messaging.Consumers.Integrations;

/// <summary>
/// CAL-CONN-001 post-commit cleanup. The connection/binding lifecycle is
/// already durable before this consumer runs. Physical secret cleanup is a
/// separate provider-neutral effect with broker-owned retry and dead-letter
/// handling; it never participates in the local aggregate transaction.
/// For a Google or Slack connection the grant is first revoked at the provider (UC-INT-B04), then the stored secret
/// is destroyed. The provider call is best-effort: a transient failure is redelivered within a bounded budget
/// (<see cref="IntegrationGrantRevokePolicy"/>), and when it still fails or the provider refuses it the failure is
/// recorded in the audit trail and the secret is destroyed anyway, so a provider outage never blocks a disconnect.
/// </summary>
[OrderingNotApplicable("Revocation is a single terminal fact per connection; cleanup of the connection's secrets is idempotent and nothing supersedes it.")]
public sealed class IntegrationConnectionRevokedConsumer
    : IConsumer<IntegrationConnectionRevokedIntegrationEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly IIntegrationSecretStore _secretStore;
    private readonly IIntegrationProviderGrantRevoker _grantRevoker;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<IntegrationConnectionRevokedConsumer> _logger;

    public IntegrationConnectionRevokedConsumer(
        ApplicationDbContext db,
        IIntegrationSecretStore secretStore,
        IIntegrationProviderGrantRevoker grantRevoker,
        IDateTimeProvider clock,
        ILogger<IntegrationConnectionRevokedConsumer> logger)
    {
        _db = db;
        _secretStore = secretStore;
        _grantRevoker = grantRevoker;
        _clock = clock;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<IntegrationConnectionRevokedIntegrationEvent> context)
    {
        var message = context.Message;
        var secretVersions = await _db.IntegrationSecretVersions
            .Where(version => version.ConnectionId == message.ConnectionId)
            .Distinct()
            .ToListAsync(context.CancellationToken);
        var references = secretVersions
            .Select(version => version.SecretReference.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (references.Count == 0)
        {
            _logger.LogInformation(
                "No physical secrets require cleanup for revoked integration connection {ConnectionId}",
                message.ConnectionId);
            return;
        }

        var provider = await _db.IntegrationConnections
            .Where(c => c.Id == message.ConnectionId && c.WorkspaceId == message.WorkspaceId)
            .Select(c => (IntegrationProvider?)c.Provider)
            .FirstOrDefaultAsync(context.CancellationToken);

        foreach (var reference in references)
        {
            if (provider is IntegrationProvider.Google or IntegrationProvider.Slack or IntegrationProvider.Github)
            {
                await RevokeGrantAtProviderAsync(context, provider.Value, reference);
            }

            try
            {
                var result = await _secretStore.RevokeAsync(reference, context.CancellationToken);
                switch (result.Outcome)
                {
                    case ProviderCleanupOutcome.Success:
                        break;
                    case ProviderCleanupOutcome.Retryable:
                        throw new IntegrationSecretCleanupRetryableException(
                            message.ConnectionId,
                            reference,
                            result.Detail ?? "provider cleanup requested a retry");
                    case ProviderCleanupOutcome.Unknown:
                        throw new IntegrationSecretCleanupUnknownException(
                            message.ConnectionId,
                            reference,
                            result.Detail ?? "provider cleanup outcome is unknown");
                    case ProviderCleanupOutcome.Terminal:
                        throw new IntegrationSecretCleanupTerminalException(
                            message.ConnectionId,
                            reference,
                            result.Detail ?? "provider cleanup failed terminally");
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (IntegrationSecretCleanupRetryableException)
            {
                throw;
            }
            catch (IntegrationSecretCleanupUnknownException)
            {
                throw;
            }
            catch (IntegrationSecretCleanupTerminalException)
            {
                throw;
            }
            catch (ArgumentException ex)
            {
                throw new IntegrationSecretCleanupTerminalException(
                    message.ConnectionId,
                    reference,
                    ex.Message,
                    ex);
            }
            catch (TimeoutException ex)
            {
                throw new IntegrationSecretCleanupUnknownException(
                    message.ConnectionId,
                    reference,
                    ex.Message,
                    ex);
            }
            catch (Exception ex)
            {
                throw new IntegrationSecretCleanupRetryableException(
                    message.ConnectionId,
                    reference,
                    ex.Message,
                    ex);
            }
        }

        await _db.SaveChangesAsync(context.CancellationToken);
        _logger.LogInformation(
            "Physical secret cleanup completed for revoked integration connection {ConnectionId}",
            message.ConnectionId);
    }

    /// <summary>
    /// Revokes the grant behind one stored token set at the provider. Nothing is called when the secret is already
    /// destroyed (a redelivery after the work was done), so the same fact never revokes twice. Throws only to be redelivered.
    /// </summary>
    private async Task RevokeGrantAtProviderAsync(
        ConsumeContext<IntegrationConnectionRevokedIntegrationEvent> context, IntegrationProvider provider, string reference)
    {
        var message = context.Message;
        var stored = await _secretStore.ReadAsync(reference, context.CancellationToken);
        if (stored is null || !TryParseTokens(stored, out var accessToken, out var refreshToken)) return;

        var result = await _grantRevoker.RevokeAsync(provider, accessToken, refreshToken, context.CancellationToken);
        var attempt = context.GetRetryAttempt() + 1;
        if (result.Outcome == ProviderCleanupOutcome.Retryable && attempt <= IntegrationGrantRevokePolicy.MaxRedeliveries)
        {
            throw new IntegrationProviderRevokeRetryableException(message.ConnectionId, provider, attempt);
        }

        var succeeded = result.Outcome == ProviderCleanupOutcome.Success;
        // The row names the provider, the outcome and the attempt; never a token or the provider's response body.
        _db.EnterpriseAuditLogs.Add(new AuditLog(
            message.WorkspaceId, null, "System",
            succeeded ? IntegrationGrantRevokePolicy.RevokedAction : IntegrationGrantRevokePolicy.RevokeFailedAction,
            "integrations.connection", message.ConnectionId, null, null,
            succeeded ? "Info" : "Warning", succeeded ? "Succeeded" : "Failed",
            null, null, null, null, null, null, null,
            JsonSerializer.SerializeToDocument(new { provider = provider.ToString(), outcome = result.Outcome.ToString(), attempts = attempt }),
            _clock.UtcNow));
        if (!succeeded)
        {
            _logger.LogWarning(
                "The {Provider} grant of revoked integration connection {ConnectionId} was not revoked after {Attempts} attempt(s): {Outcome}",
                provider, message.ConnectionId, attempt, result.Outcome);
        }
    }

    private static bool TryParseTokens(string stored, out string accessToken, out string? refreshToken)
    {
        accessToken = string.Empty;
        refreshToken = null;
        try
        {
            using var document = JsonDocument.Parse(stored);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("accessToken", out var access)
                || access.GetString() is not { Length: > 0 } token)
            {
                return false;
            }

            accessToken = token;
            refreshToken = root.TryGetProperty("refreshToken", out var refresh) ? refresh.GetString() : null;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

/// <summary>The bounded redelivery budget of the provider-side revoke, and the audit actions that record its result.</summary>
public static class IntegrationGrantRevokePolicy
{
    public const string RevokedAction = "IntegrationProviderGrantRevoked";
    public const string RevokeFailedAction = "IntegrationProviderRevokeFailed";

    /// <summary>The wait before each redelivery; the consumer gives up (records the failure, destroys the secret) after the last.</summary>
    public static readonly IReadOnlyList<TimeSpan> RedeliveryIntervals =
        [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    public static int MaxRedeliveries => RedeliveryIntervals.Count;
}

public sealed class IntegrationProviderRevokeRetryableException(Guid connectionId, IntegrationProvider provider, int attempt)
    : InvalidOperationException($"The {provider} grant of connection {connectionId} could not be revoked on attempt {attempt}; it will be redelivered.");

public sealed class IntegrationSecretCleanupRetryableException : Exception
{
    public IntegrationSecretCleanupRetryableException(Guid connectionId, string reference, string detail, Exception? inner = null)
        : base($"Retryable secret cleanup failed for connection {connectionId}, reference {reference}: {detail}", inner)
    {
    }
}

public sealed class IntegrationSecretCleanupUnknownException : Exception
{
    public IntegrationSecretCleanupUnknownException(Guid connectionId, string reference, string detail, Exception? inner = null)
        : base($"Unknown secret cleanup outcome for connection {connectionId}, reference {reference}: {detail}", inner)
    {
    }
}

public sealed class IntegrationSecretCleanupTerminalException : ArgumentException
{
    public IntegrationSecretCleanupTerminalException(Guid connectionId, string reference, string detail, Exception? inner = null)
        : base($"Terminal secret cleanup failure for connection {connectionId}, reference {reference}: {detail}", inner)
    {
    }
}
