using Notrelix.Domain.Integrations.Connections.Events;
using Notrelix.Domain.Integrations.Rules;
using static Notrelix.Domain.Integrations.IntegrationRuleCodes;

namespace Notrelix.Domain.Integrations.Connections;

public class IntegrationScope : Entity
{
    public Guid ConnectionId { get; private set; }
    public string Scope { get; private set; } = null!;

    private IntegrationScope() : base() { }

    public static IntegrationScope Create(Guid connectionId, string scope)
    {
        Guard.NotEmpty(connectionId);
        Guard.NotNullOrWhiteSpace(scope);

        return new IntegrationScope
        {
            ConnectionId = connectionId,
            Scope = scope.Trim()
        };
    }
}

public class IntegrationSecretVersion : Entity
{
    public Guid ConnectionId { get; private set; }
    public string Version { get; private set; } = null!;
    public SecretRef SecretReference { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }

    private IntegrationSecretVersion() : base() { }

    public static IntegrationSecretVersion Create(Guid connectionId, string version, SecretRef secretRef, DateTimeOffset createdAt)
    {
        Guard.NotEmpty(connectionId);
        Guard.NotNullOrWhiteSpace(version);
        Guard.NotNull(secretRef);

        return new IntegrationSecretVersion
        {
            ConnectionId = connectionId,
            Version = version.Trim(),
            SecretReference = secretRef,
            CreatedAt = createdAt
        };
    }
}

public class IntegrationConnection : SoftDeletableAggregateRoot, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public IntegrationProvider Provider { get; private set; }
    public IntegrationConnectionStatus Status { get; private set; }
    public string? ProviderAccountId { get; private set; }

    /// <summary>What the member recognizes the provider account by (an email, a workspace name); the identity is <see cref="ProviderAccountId"/>.</summary>
    public string? ProviderAccountName { get; private set; }
    public string? ErrorDetail { get; private set; }
    /// <summary>When the access token stops being valid; null when the provider did not say (a webhook, or a Slack token that does not rotate).</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    /// <summary>
    /// The refresh claim: a worker that holds it has the access token renewed until this instant, and no other worker
    /// renews it before then. It is also the earliest next attempt after a transient refresh failure.
    /// </summary>
    public DateTimeOffset? RefreshLeaseUntil { get; private set; }

    /// <summary>The discriminator and schema version of this connection's configuration (see <see cref="IntegrationConfigurationSchema"/>).</summary>
    public string? ConfigurationKind { get; private set; }
    public int ConfigurationVersion { get; private set; }

    /// <summary>Whether this build understands the stored configuration; a connection that fails this is not acted on.</summary>
    public bool IsConfigurationUsable =>
        IntegrationConfigurationSchema.IsUsable(Provider, ConfigurationKind, ConfigurationVersion, TargetUrl);

    /// <summary>The address an outgoing webhook connection delivers to; absent for OAuth providers.</summary>
    public string? TargetUrl { get; private set; }
    public DateTimeOffset? LastSuccessAt { get; private set; }
    public DateTimeOffset? LastErrorAt { get; private set; }

    /// <summary>The receiver's rate-limit wait ends at this time: the sync health reads rate-limited until then.</summary>
    public DateTimeOffset? RateLimitedUntil { get; private set; }

    // Current secret state (replaces unbounded _secretVersions collection)
    public string? CurrentSecretVersion { get; private set; }
    public SecretRef? CurrentSecretRef { get; private set; }
    public DateTimeOffset? SecretRotatedAt { get; private set; }

    private readonly List<IntegrationScope> _scopes = new();
    public IReadOnlyCollection<IntegrationScope> Scopes => _scopes.AsReadOnly();

    private IntegrationConnection() : base() { }

    private static string? NormalizeProviderAccountId(string? providerAccountId)
    {
        return string.IsNullOrWhiteSpace(providerAccountId)
            ? null
            : providerAccountId.Trim();
    }

    public static IntegrationConnection Create(
        Guid accountId,
        Guid workspaceId,
        IntegrationProvider provider,
        Guid createdBy,
        DateTimeOffset createdAt,
        string? providerAccountId = null,
        DateTimeOffset? expiresAt = null,
        string? targetUrl = null,
        string? providerAccountName = null)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(createdBy);

        if (expiresAt.HasValue && expiresAt.Value <= createdAt)
        {
            throw new BusinessRuleException(Integrations_Connection_ExpirationMustBeFuture, "Expiration time must be in the future.");
        }

        var normalizedProviderAccountId = NormalizeProviderAccountId(providerAccountId);

        var connection = new IntegrationConnection
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            Provider = provider,
            Status = IntegrationConnectionStatus.Active,
            ProviderAccountId = normalizedProviderAccountId,
            ProviderAccountName = ProviderText.Plain(providerAccountName, 256).Text,
            ConfigurationKind = IntegrationConfigurationSchema.KindOf(provider),
            ConfigurationVersion = IntegrationConfigurationSchema.KindOf(provider) is { } kind ? IntegrationConfigurationSchema.Current(kind) : 0,
            ExpiresAt = expiresAt,
            TargetUrl = string.IsNullOrWhiteSpace(targetUrl) ? null : targetUrl.Trim()
        };

        connection.SetAuditOnCreate(createdBy, createdAt);
        connection.RaiseDomainEvent(new IntegrationConnectionCreatedDomainEvent(accountId, workspaceId, connection.Id, provider, createdBy, createdAt));

        return connection;
    }

    public void Disconnect(Guid updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        if (Status == IntegrationConnectionStatus.Revoked) return;

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        Status = IntegrationConnectionStatus.Revoked;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new IntegrationConnectionRevokedDomainEvent(AccountId, WorkspaceId, Id, updatedBy, occurredAt));
    }

    /// <summary>Stops deliveries and syncs without losing the connection; only an active or failing connection pauses.</summary>
    public void Pause(Guid updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        if (Status == IntegrationConnectionStatus.Paused) return;
        if (Status is IntegrationConnectionStatus.Revoked or IntegrationConnectionStatus.Expired)
        {
            throw new BusinessRuleException(Integrations_Connection_NotUsable, "A disconnected or expired connection cannot be paused.");
        }

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        Status = IntegrationConnectionStatus.Paused;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseStateChanged(occurredAt);
    }

    /// <summary>Lets a paused connection work again; it is active until a delivery fails.</summary>
    public void Resume(Guid updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        if (Status != IntegrationConnectionStatus.Paused) return;

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        Status = IntegrationConnectionStatus.Active;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseStateChanged(occurredAt);
    }

    /// <summary>
    /// Points an outgoing webhook at another address. The caller has already checked the address; the signing secret does not change.
    /// The same address is a no-op. A rate-limit wait belonged to the old receiver, so it ends with the old address.
    /// </summary>
    public void ChangeTargetUrl(string targetUrl, Guid updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        Guard.NotNullOrWhiteSpace(targetUrl);
        if (Provider != IntegrationProvider.Webhook || Status is not (IntegrationConnectionStatus.Active or IntegrationConnectionStatus.Paused))
        {
            throw new BusinessRuleException(Integrations_Connection_NotUsable, "Only an active or paused outgoing webhook has an address to change.");
        }

        var trimmed = targetUrl.Trim();
        if (string.Equals(TargetUrl, trimmed, StringComparison.Ordinal)) return;

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        TargetUrl = trimmed;
        RateLimitedUntil = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseStateChanged(occurredAt);
    }

    /// <summary>A delivery reached the target: a failing connection is healthy again; a paused one stays paused.</summary>
    public void RecordSuccess(DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        if (Status is IntegrationConnectionStatus.Revoked or IntegrationConnectionStatus.Expired) return;
        if (LastSuccessAt.HasValue && LastSuccessAt.Value >= occurredAt && Status != IntegrationConnectionStatus.Error) return;

        var recovered = LastSuccessAt is null || LastDeliveryFailed || RateLimitedUntil is not null || Status == IntegrationConnectionStatus.Error;
        LastSuccessAt = occurredAt;
        RateLimitedUntil = null;
        if (Status == IntegrationConnectionStatus.Error) Status = IntegrationConnectionStatus.Active;
        IncrementVersion();
        if (recovered) RaiseStateChanged(occurredAt);
    }

    /// <summary>
    /// A receiver answered with a rate limit and a Retry-After: the sync health reads rate-limited until <paramref name="until"/>.
    /// The status and the failure record do not change: a rate limit is not a failure.
    /// </summary>
    public void RecordRateLimited(DateTimeOffset until, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        if (Status is IntegrationConnectionStatus.Revoked or IntegrationConnectionStatus.Expired) return;
        if (RateLimitedUntil is { } current && current >= until) return;

        var started = RateLimitedUntil is null;
        RateLimitedUntil = until;
        IncrementVersion();
        if (started) RaiseStateChanged(occurredAt);
    }

    /// <summary>The last delivery failed and no delivery has succeeded since: the sync health is Failed while the status stays as it was.</summary>
    public bool LastDeliveryFailed => LastErrorAt.HasValue && (!LastSuccessAt.HasValue || LastErrorAt.Value > LastSuccessAt.Value);

    /// <summary>
    /// A delivery was given up on: the error and its time are kept and the sync health reads Failed until a delivery succeeds.
    /// The status is not touched: it says whether the connection is usable (Error is for a grant problem), health says how the last runs went.
    /// </summary>
    public void RecordFailure(string error, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        Guard.NotNullOrWhiteSpace(error);
        if (Status is IntegrationConnectionStatus.Revoked or IntegrationConnectionStatus.Expired) return;

        var detail = error.Trim();
        var news = !LastDeliveryFailed || ErrorDetail != detail;
        ErrorDetail = detail;
        LastErrorAt = occurredAt;
        RateLimitedUntil = null;
        IncrementVersion();
        if (news) RaiseStateChanged(occurredAt);
    }

    private void RaiseStateChanged(DateTimeOffset occurredAt) =>
        RaiseDomainEvent(new IntegrationConnectionStateChangedDomainEvent(AccountId, WorkspaceId, Id, occurredAt));

    public void Reconnect(
        string? providerAccountId, DateTimeOffset? expiresAt, Guid updatedBy, DateTimeOffset occurredAt, string? providerAccountName = null)
    {
        EnsureNotDeleted();
        if (expiresAt.HasValue && expiresAt.Value <= occurredAt)
        {
            throw new BusinessRuleException(Integrations_Connection_ExpirationMustBeFuture, "Expiration time must be in the future.");
        }

        var normalizedProviderAccountId = NormalizeProviderAccountId(providerAccountId);
        var normalizedProviderAccountName = ProviderText.Plain(providerAccountName, 256).Text;

        // No-op detection: already Active with same values and no pending error
        if (Status == IntegrationConnectionStatus.Active &&
            ProviderAccountId == normalizedProviderAccountId &&
            ProviderAccountName == normalizedProviderAccountName &&
            ExpiresAt == expiresAt &&
            ErrorDetail is null)
        {
            return;
        }

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        Status = IntegrationConnectionStatus.Active;
        ProviderAccountId = normalizedProviderAccountId;
        ProviderAccountName = normalizedProviderAccountName;
        ExpiresAt = expiresAt;
        ErrorDetail = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new IntegrationConnectionReauthorizedDomainEvent(AccountId, WorkspaceId, Id, updatedBy, occurredAt));
    }

    /// <param name="updatedBy">The member who ended the grant, or null when the system did (a refresh the provider refused).</param>
    public void MarkExpired(Guid? updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        if (Status == IntegrationConnectionStatus.Expired) return;

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        Status = IntegrationConnectionStatus.Expired;
        RefreshLeaseUntil = null;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new IntegrationConnectionExpiredDomainEvent(AccountId, WorkspaceId, Id, updatedBy, occurredAt));
    }

    public void MarkError(string error, Guid updatedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        Guard.NotNullOrWhiteSpace(error);

        var trimmedError = error.Trim();

        // No-op detection: already Error with same detail
        if (Status == IntegrationConnectionStatus.Error && ErrorDetail == trimmedError)
        {
            return;
        }

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        ErrorDetail = trimmedError;
        Status = IntegrationConnectionStatus.Error;
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new IntegrationConnectionErrorRecordedDomainEvent(AccountId, WorkspaceId, Id, trimmedError, updatedBy, occurredAt));
    }

    public void RotateSecret(string version, SecretRef secretRef, Guid updatedBy, DateTimeOffset occurredAt)
        => Rotate(version, secretRef, updatedBy, occurredAt, expiresAt: ExpiresAt, keepExpiry: true);

    /// <summary>
    /// Stores a new credential version of an OAuth grant together with the access token's expiry (null when the provider
    /// did not say). The refresh claim is released: the new credential ends the renewal that was in progress.
    /// </summary>
    public void RotateAccessToken(
        string version, SecretRef secretRef, DateTimeOffset? accessTokenExpiresAt, Guid? updatedBy, DateTimeOffset occurredAt)
        => Rotate(version, secretRef, updatedBy, occurredAt, expiresAt: accessTokenExpiresAt, keepExpiry: false);

    private void Rotate(
        string version, SecretRef secretRef, Guid? updatedBy, DateTimeOffset occurredAt, DateTimeOffset? expiresAt, bool keepExpiry)
    {
        EnsureNotDeleted();
        Guard.NotNullOrWhiteSpace(version);
        Guard.NotNull(secretRef);

        var trimmedVersion = version.Trim();

        // No-op detection: same version and secret ref
        if (CurrentSecretVersion == trimmedVersion && CurrentSecretRef == secretRef)
        {
            return;
        }

        var pending = PrepareAuditUpdate(updatedBy, occurredAt);
        CurrentSecretVersion = trimmedVersion;
        CurrentSecretRef = secretRef;
        SecretRotatedAt = occurredAt;
        if (!keepExpiry)
        {
            ExpiresAt = expiresAt;
            RefreshLeaseUntil = null;
        }
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new IntegrationSecretRotatedDomainEvent(AccountId, WorkspaceId, Id, trimmedVersion, updatedBy, occurredAt));
    }

    /// <summary>
    /// Claims the right to renew this grant's access token until <paramref name="leaseUntil"/>. The claim is a write of the
    /// row: of two workers that read the same version, only the first save commits, so the other one does not renew.
    /// </summary>
    public void ClaimForRefresh(DateTimeOffset leaseUntil)
    {
        EnsureNotDeleted();
        RefreshLeaseUntil = WholeSeconds(leaseUntil);
        IncrementVersion();
    }

    /// <summary>Gives the claim back: null when the renewal is over, or the instant of the next attempt after a transient failure.</summary>
    public void ReleaseRefreshClaim(DateTimeOffset? retryAt)
    {
        EnsureNotDeleted();
        RefreshLeaseUntil = retryAt is null ? null : WholeSeconds(retryAt.Value);
        IncrementVersion();
    }

    // The lease is compared after a round trip through the database, which keeps microseconds: whole seconds compare equal.
    private static DateTimeOffset WholeSeconds(DateTimeOffset instant)
        => new(instant.Ticks - instant.Ticks % TimeSpan.TicksPerSecond, instant.Offset);

    public void AddScope(string scope, Guid addedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        Guard.NotNullOrWhiteSpace(scope);
        var trimmedScope = scope.Trim();
        if (_scopes.Any(s => s.Scope == trimmedScope)) return;

        var pending = PrepareAuditUpdate(addedBy, occurredAt);
        _scopes.Add(IntegrationScope.Create(Id, trimmedScope));
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new IntegrationScopeAddedDomainEvent(AccountId, WorkspaceId, Id, trimmedScope, addedBy, occurredAt));
    }

    public void RemoveScope(string scope, Guid removedBy, DateTimeOffset occurredAt)
    {
        EnsureNotDeleted();
        Guard.NotNullOrWhiteSpace(scope);
        var trimmedScope = scope.Trim();
        var scopeObj = _scopes.FirstOrDefault(s => s.Scope == trimmedScope);
        if (scopeObj == null) return;

        var pending = PrepareAuditUpdate(removedBy, occurredAt);
        _scopes.Remove(scopeObj);
        ApplyAuditUpdate(pending);
        IncrementVersion();
        RaiseDomainEvent(new IntegrationScopeRemovedDomainEvent(AccountId, WorkspaceId, Id, trimmedScope, removedBy, occurredAt));
    }

    public void Delete(Guid deletedBy, DateTimeOffset deletedAt, string? reason = null)
    {
        Guard.NotEmpty(deletedBy);
        if (IsDeleted) return;
        var pendingDeletion = PrepareDeletion(deletedBy, deletedAt, reason);
        ApplyDeletion(pendingDeletion);
        IncrementVersion();
        RaiseDomainEvent(new IntegrationConnectionDeletedDomainEvent(AccountId, WorkspaceId, Id, deletedBy, deletedAt));
    }

    public void Restore(Guid restoredBy, DateTimeOffset restoredAt)
    {
        Guard.NotEmpty(restoredBy);
        if (!IsDeleted) return;
        var pendingRestore = PrepareRestore(restoredBy, restoredAt);
        ApplyRestore(pendingRestore);
        IncrementVersion();
        RaiseDomainEvent(new IntegrationConnectionRestoredDomainEvent(AccountId, WorkspaceId, Id, restoredBy, restoredAt));
    }
}
