using System.Text.Json;
using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Audit;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// OAuth access-token renewal. Bound from <c>Integrations:TokenRefresh</c> and validated on start.
/// </summary>
public sealed class IntegrationTokenRefreshOptions
{
    public const string SectionName = "Integrations:TokenRefresh";

    /// <summary>When false no token is renewed. Default true.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Time between passes. Default one minute.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>A token that expires within this window is renewed. Default ten minutes.</summary>
    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>How long a worker holds the renewal of one connection. Default five minutes, longer than a provider call.</summary>
    public TimeSpan Lease { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>The wait before the next attempt after a transient provider failure. Default five minutes.</summary>
    public TimeSpan RetryAfter { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Maximum connections read per pass. Default 200.</summary>
    public int BatchSize { get; init; } = 200;
}

public sealed class IntegrationTokenRefreshOptionsValidator : IValidateOptions<IntegrationTokenRefreshOptions>
{
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromHours(1);
    public const int MaxBatchSize = 5_000;

    public ValidateOptionsResult Validate(string? name, IntegrationTokenRefreshOptions options)
    {
        var failures = new List<string>();
        var section = IntegrationTokenRefreshOptions.SectionName;

        if (options.Interval < MinInterval || options.Interval > MaxInterval)
            failures.Add($"{section}:Interval must be between {MinInterval} and {MaxInterval}.");
        if (options.Window < options.Interval || options.Window > TimeSpan.FromHours(1))
            failures.Add($"{section}:Window must be at least Interval and at most one hour, so every pass sees each token before it expires.");
        if (options.Lease < TimeSpan.FromSeconds(30) || options.Lease > TimeSpan.FromMinutes(15))
            failures.Add($"{section}:Lease must be between 30 seconds and 15 minutes.");
        if (options.RetryAfter < TimeSpan.FromMinutes(1) || options.RetryAfter > TimeSpan.FromHours(1))
            failures.Add($"{section}:RetryAfter must be between one minute and one hour.");
        if (options.BatchSize is < 1 or > MaxBatchSize)
            failures.Add($"{section}:BatchSize must be between 1 and {MaxBatchSize}.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// One pass over the OAuth connections whose access token expires within the window. Every connection is handled on its own, in
/// the system (worker) scope, in its own transactions:
/// <list type="number">
/// <item>Claim: a write of the row with the renewal lease. Of two workers that read the same version only one save commits, so
/// only one of them calls the provider (the other one's save fails and it moves on).</item>
/// <item>Renew: the provider call runs outside any transaction, with the refresh token read from the secret store.</item>
/// <item>Commit: the new credential version (staged blob, version row and new expiry) commits in one transaction, but only while the
/// claim is still this worker's and the grant is still live; otherwise nothing is stored. The previous blob is then retired.</item>
/// </list>
/// A provider that refuses the refresh token ends the grant: the connection becomes Expired (the member reauthorizes it)
/// and an audit row records it. A transient failure changes nothing except the time of the next attempt.
/// </summary>
internal sealed class IntegrationTokenRefreshSweeper
{
    private static readonly SystemOperationReason SweepReason =
        new("Integrations", "Renew the OAuth access tokens that expire soon");

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IDateTimeProvider _clock;
    private readonly IIntegrationOAuthClient _client;
    private readonly IIntegrationSecretStore _secrets;
    private readonly IntegrationTokenRefreshOptions _options;
    private readonly ILogger<IntegrationTokenRefreshSweeper> _logger;

    public IntegrationTokenRefreshSweeper(
        ApplicationDbContext context,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        IDateTimeProvider clock,
        IIntegrationOAuthClient client,
        IIntegrationSecretStore secrets,
        IOptions<IntegrationTokenRefreshOptions> options,
        ILogger<IntegrationTokenRefreshSweeper> logger)
    {
        _context = context;
        _tenant = tenant;
        _rls = rls;
        _clock = clock;
        _client = client;
        _secrets = secrets;
        _options = options.Value;
        _logger = logger;
    }

    /// <returns>The number of access tokens renewed in this pass.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var renewed = 0;
        foreach (var id in await ReadDueAsync(cancellationToken))
        {
            try
            {
                if (await RenewAsync(id, cancellationToken)) renewed++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another worker or a member changed the connection first. The next pass decides again from the row as it is now.
                _context.ChangeTracker.Clear();
                _logger.LogInformation("Integration connection {ConnectionId} changed during its token renewal; it is looked at again later", id);
            }
        }

        if (renewed > 0) _logger.LogInformation("Integration token refresh renewed {Count} access tokens", renewed);
        return renewed;
    }

    private async Task<List<Guid>> ReadDueAsync(CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "integration-token-refresh.read", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var now = _clock.UtcNow;
        var horizon = now + _options.Window;
        var ids = await _context.IntegrationConnections
            .AsNoTracking()
            .Where(c => c.DeletedAt == null
                        && (c.Status == IntegrationConnectionStatus.Active || c.Status == IntegrationConnectionStatus.Paused)
                        && c.ExpiresAt != null && c.ExpiresAt <= horizon
                        && (c.RefreshLeaseUntil == null || c.RefreshLeaseUntil <= now))
            .OrderBy(c => c.ExpiresAt)
            .ThenBy(c => c.Id)
            .Take(_options.BatchSize)
            .Select(c => c.Id)
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return ids;
    }

    /// <returns>True when a new access token was stored for the connection.</returns>
    private async Task<bool> RenewAsync(Guid connectionId, CancellationToken cancellationToken)
    {
        var refresh = await ClaimAsync(connectionId, cancellationToken);
        if (refresh is null) return false;

        var (provider, lease, previousReference, refreshToken, reason) = refresh.Value;
        IntegrationTokenRefreshResult result;
        if (reason is not null)
        {
            result = new IntegrationTokenRefreshResult(IntegrationTokenRefreshOutcome.Revoked, Detail: reason);
        }
        else
        {
            try
            {
                result = await _client.RefreshAsync(provider, refreshToken!, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The exception text may echo request details, so only its type is logged.
                result = new IntegrationTokenRefreshResult(IntegrationTokenRefreshOutcome.Transient, Detail: ex.GetType().Name);
            }
        }

        _logger.LogInformation(
            "Integration connection {ConnectionId} ({Provider}) token refresh: {Outcome}. {Detail}",
            connectionId, provider, result.Outcome, result.Detail);

        return result.Outcome switch
        {
            IntegrationTokenRefreshOutcome.Refreshed => await CommitRefreshAsync(
                connectionId, lease, previousReference, provider, result, refreshToken!, cancellationToken),
            IntegrationTokenRefreshOutcome.Revoked => await EndGrantAsync(connectionId, lease, provider, reason ?? result.Detail, cancellationToken),
            _ => await DeferAsync(connectionId, lease, cancellationToken),
        };
    }

    /// <summary>Takes the renewal of one connection, or returns null when it is not due or another worker holds it.</summary>
    private async Task<(IntegrationProvider Provider, DateTimeOffset Lease, string? PreviousReference, string? RefreshToken, string? Reason)?> ClaimAsync(
        Guid connectionId, CancellationToken cancellationToken)
    {
        _context.ChangeTracker.Clear();
        using var system = new SystemContextScope(_tenant, _logger, "integration-token-refresh.claim", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var now = _clock.UtcNow;
        var connection = await _context.IntegrationConnections.FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
        if (connection is null
            || connection.DeletedAt is not null
            || connection.Status is not (IntegrationConnectionStatus.Active or IntegrationConnectionStatus.Paused)
            || connection.ExpiresAt is not { } expiresAt
            || expiresAt > now + _options.Window
            || connection.RefreshLeaseUntil is { } held && held > now)
        {
            await transaction.RollbackAsync(cancellationToken);
            return null;
        }

        var reference = await CurrentReferenceAsync(connection, cancellationToken);
        string? refreshToken = null;
        string? reason = null;
        if (reference is null)
        {
            reason = "no stored credential";
        }
        else
        {
            var tokenSet = await _secrets.ReadAsync(reference, cancellationToken);
            refreshToken = tokenSet is null ? null : RefreshTokenOf(tokenSet);
            if (string.IsNullOrEmpty(refreshToken)) reason = "no refresh token";
        }

        connection.ClaimForRefresh(now + _options.Lease);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (connection.Provider, connection.RefreshLeaseUntil!.Value, reference, refreshToken, reason);
    }

    private async Task<bool> CommitRefreshAsync(
        Guid connectionId, DateTimeOffset lease, string? previousReference, IntegrationProvider provider,
        IntegrationTokenRefreshResult result, string usedRefreshToken, CancellationToken cancellationToken)
    {
        // A provider that does not rotate its refresh token keeps the one that was used.
        var tokens = result.Tokens!;
        var secret = JsonSerializer.Serialize(new { accessToken = tokens.AccessToken, refreshToken = tokens.RefreshToken ?? usedRefreshToken });

        _context.ChangeTracker.Clear();
        using (var system = new SystemContextScope(_tenant, _logger, "integration-token-refresh.commit", SweepReason))
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            await _rls.ApplyAsync(cancellationToken);

            var now = _clock.UtcNow;
            var connection = await _context.IntegrationConnections.FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
            if (!HoldsClaim(connection, lease))
            {
                // The claim was lost or the grant ended while the provider was called: the new token is not kept.
                await transaction.RollbackAsync(cancellationToken);
                _logger.LogInformation("Integration connection {ConnectionId} no longer needs its renewed token; it is not stored", connectionId);
                return false;
            }

            var version = (int.Parse(connection!.CurrentSecretVersion ?? "0") + 1).ToString();
            var reference = SecretRef.Create(await _secrets.StoreAsync(secret, cancellationToken));
            connection.RotateAccessToken(version, reference, IntegrationTokenExpiry.At(now, tokens.ExpiresInSeconds), null, now);
            _context.IntegrationSecretVersions.Add(IntegrationSecretVersion.Create(connection.Id, version, reference, now));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // The previous credential is no longer read: retire it. A failure here leaves an unread blob and changes no state.
        if (previousReference is not null)
        {
            try
            {
                using var system = new SystemContextScope(_tenant, _logger, "integration-token-refresh.retire", SweepReason);
                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
                await _rls.ApplyAsync(cancellationToken);
                var retired = await _secrets.RevokeAsync(previousReference, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                if (retired.Outcome != ProviderCleanupOutcome.Success)
                    _logger.LogWarning("Integration connection {ConnectionId} previous credential was not retired ({Outcome})", connectionId, retired.Outcome);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning("Integration connection {ConnectionId} previous credential was not retired ({ExceptionType})", connectionId, ex.GetType().Name);
            }
        }

        _logger.LogInformation("Integration connection {ConnectionId} ({Provider}) access token renewed", connectionId, provider);
        return true;
    }

    /// <summary>The provider refused the refresh token: the connection becomes Expired, and the member is asked to reauthorize.</summary>
    private async Task<bool> EndGrantAsync(
        Guid connectionId, DateTimeOffset lease, IntegrationProvider provider, string reason, CancellationToken cancellationToken)
    {
        _context.ChangeTracker.Clear();
        using var system = new SystemContextScope(_tenant, _logger, "integration-token-refresh.expire", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var now = _clock.UtcNow;
        var connection = await _context.IntegrationConnections.FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
        if (!HoldsClaim(connection, lease) || connection!.Status is not (IntegrationConnectionStatus.Active or IntegrationConnectionStatus.Paused))
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        connection.MarkExpired(null, now);
        _context.EnterpriseAuditLogs.Add(new AuditLog(
            connection.WorkspaceId, null, "System", IntegrationConnectionAudit.GrantEnded, IntegrationConnectionAudit.ConnectionResourceKind, connection.Id,
            null, null, "Warning", "Succeeded", null, null, null, null, null, null, null,
            JsonSerializer.SerializeToDocument(new { provider = provider.ToString(), reason }), now));
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger.LogWarning("Integration connection {ConnectionId} ({Provider}) grant ended; reauthorization is needed", connectionId, provider);
        return false;
    }

    /// <summary>A transient failure: nothing changes but the time of the next attempt.</summary>
    private async Task<bool> DeferAsync(Guid connectionId, DateTimeOffset lease, CancellationToken cancellationToken)
    {
        _context.ChangeTracker.Clear();
        using var system = new SystemContextScope(_tenant, _logger, "integration-token-refresh.defer", SweepReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var connection = await _context.IntegrationConnections.FirstOrDefaultAsync(c => c.Id == connectionId, cancellationToken);
        if (HoldsClaim(connection, lease))
        {
            connection!.ReleaseRefreshClaim(_clock.UtcNow + _options.RetryAfter);
            await _context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return false;
    }

    private bool HoldsClaim(IntegrationConnection? connection, DateTimeOffset lease)
        => connection is { DeletedAt: null, Status: IntegrationConnectionStatus.Active or IntegrationConnectionStatus.Paused }
           && connection.RefreshLeaseUntil == lease;

    private async Task<string?> CurrentReferenceAsync(IntegrationConnection connection, CancellationToken cancellationToken)
    {
        if (connection.CurrentSecretVersion is not { } version) return null;
        return await _context.IntegrationSecretVersions
            .Where(v => v.ConnectionId == connection.Id && v.Version == version)
            .Select(v => v.SecretReference.Value)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static string? RefreshTokenOf(string tokenSet)
    {
        using var document = JsonDocument.Parse(tokenSet);
        return document.RootElement.TryGetProperty("refreshToken", out var token) ? token.GetString() : null;
    }
}

/// <summary>Renews the OAuth access tokens that are about to expire, one pass per <see cref="IntegrationTokenRefreshOptions.Interval"/>.</summary>
internal sealed class IntegrationTokenRefreshService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IntegrationTokenRefreshOptions _options;
    private readonly ILogger<IntegrationTokenRefreshService> _logger;

    public IntegrationTokenRefreshService(
        IServiceScopeFactory scopeFactory,
        IOptions<IntegrationTokenRefreshOptions> options,
        ILogger<IntegrationTokenRefreshService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("IntegrationTokenRefresh is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                var sweeper = scope.ServiceProvider.GetRequiredService<IntegrationTokenRefreshSweeper>();
                await sweeper.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Integration token refresh pass failed");
            }

            try
            {
                await Task.Delay(_options.Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
