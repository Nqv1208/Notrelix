namespace Notrelix.Domain.Billing.Operations;

/// <summary>
/// One request to the payment provider for a hosted session (checkout or portal), kept so the provider call can run outside the
/// request: the request stores the operation, a worker makes the call, and the result is read by the operation id. It is
/// written at request time only through the owner-defined <c>ops.request_billing_operation</c> function (the application login
/// has no INSERT); the worker settles it. The operation id doubles as the provider idempotency key, so an attempt repeated after
/// a crash reaches the same provider session.
/// </summary>
public sealed class BillingOperation : Entity, IAccountScoped
{
    /// <summary>Attempts after which a provider call that never settled is given up as <see cref="BillingOperationStatus.Unknown"/>.</summary>
    public const int MaxAttempts = 5;

    /// <summary>How long a worker claim holds an operation before another pass may take it.</summary>
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(2);

    /// <summary>How long a settled hosted link is handed out. The provider's own links are short-lived too.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);

    public Guid AccountId { get; private set; }
    public Guid OriginWorkspaceId { get; private set; }
    public Guid RequestedBy { get; private set; }
    public BillingOperationKind Kind { get; private set; }
    public Guid? PlanId { get; private set; }
    public string? PlanFamily { get; private set; }
    public BillingOperationStatus Status { get; private set; }
    public int Attempts { get; private set; }

    /// <summary>The operation is not offered to a worker before this time (a claim in progress, or the wait before a retry).</summary>
    public DateTimeOffset? LeaseUntil { get; private set; }

    /// <summary>A stable, safe code of the failure: never a provider message.</summary>
    public string? ErrorCode { get; private set; }

    public string? ResultUrl { get; private set; }
    public DateTimeOffset? ExpiresAt { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? SettledAt { get; private set; }

    private BillingOperation() { }

    public static BillingOperation Create(
        Guid id, Guid accountId, Guid workspaceId, Guid requestedBy, BillingOperationKind kind,
        Guid? planId, string? planFamily, DateTimeOffset requestedAt)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(requestedBy);
        if (kind == BillingOperationKind.Checkout)
        {
            Guard.NotEmpty(planId ?? Guid.Empty);
            Guard.NotNullOrWhiteSpace(planFamily);
        }

        return new BillingOperation(id, accountId, workspaceId, requestedBy, kind, planId, planFamily, requestedAt);
    }

    private BillingOperation(
        Guid id, Guid accountId, Guid workspaceId, Guid requestedBy, BillingOperationKind kind,
        Guid? planId, string? planFamily, DateTimeOffset requestedAt) : base(id)
    {
        AccountId = accountId;
        OriginWorkspaceId = workspaceId;
        RequestedBy = requestedBy;
        Kind = kind;
        PlanId = planId;
        PlanFamily = planFamily?.Trim().ToLowerInvariant();
        Status = BillingOperationStatus.Pending;
        RequestedAt = requestedAt;
    }

    /// <summary>The hosted link, only while the operation succeeded and the link is still fresh.</summary>
    public string? LinkAt(DateTimeOffset now) =>
        Status == BillingOperationStatus.Succeeded && ExpiresAt is { } expires && now < expires ? ResultUrl : null;

    /// <summary>
    /// Takes the operation for one provider attempt. Returns false when it is settled or leased to another pass. An operation
    /// that used every attempt without a settled answer becomes Unknown instead of being tried again.
    /// </summary>
    public bool TryClaim(DateTimeOffset now)
    {
        if (Status != BillingOperationStatus.Pending || LeaseUntil is { } lease && lease > now) return false;
        if (Attempts >= MaxAttempts)
        {
            MarkUnknown(now);
            return false;
        }

        Attempts++;
        LeaseUntil = now + ClaimLease;
        return true;
    }

    /// <summary>The provider did not settle the attempt: wait, then try again with the same idempotency key. After the last attempt the outcome is Unknown.</summary>
    public void RetryLater(string errorCode, DateTimeOffset now)
    {
        if (Status != BillingOperationStatus.Pending) return;
        ErrorCode = errorCode;
        if (Attempts >= MaxAttempts)
        {
            MarkUnknown(now);
            return;
        }

        LeaseUntil = now + TimeSpan.FromSeconds(15 * Attempts * Attempts);
    }

    public void MarkSucceeded(string url, DateTimeOffset now)
    {
        if (Status != BillingOperationStatus.Pending) return;
        Guard.NotNullOrWhiteSpace(url);
        Status = BillingOperationStatus.Succeeded;
        ResultUrl = url;
        ExpiresAt = now + LinkLifetime;
        ErrorCode = null;
        LeaseUntil = null;
        SettledAt = now;
    }

    public void MarkFailed(string errorCode, DateTimeOffset now)
    {
        if (Status != BillingOperationStatus.Pending) return;
        Guard.NotNullOrWhiteSpace(errorCode);
        Status = BillingOperationStatus.Failed;
        ErrorCode = errorCode;
        LeaseUntil = null;
        SettledAt = now;
    }

    public void MarkUnknown(DateTimeOffset now)
    {
        if (Status != BillingOperationStatus.Pending) return;
        Status = BillingOperationStatus.Unknown;
        ErrorCode ??= "billing.operation.unsettled";
        LeaseUntil = null;
        SettledAt = now;
    }
}
