using Notrelix.Domain.Billing.Subscriptions;

namespace Notrelix.Domain.Billing.Operations;

/// <summary>
/// One request to the payment provider (a hosted checkout or portal session, a payment attempt of an invoice, a link to an
/// invoice document, the end of a subscription or its withdrawal), kept so the provider call can run outside the request: the request stores the operation, a worker makes the
/// call, and the result is read by the operation id. It is written at request time only through the owner-defined
/// <c>ops.request_billing_operation</c>, <c>ops.request_billing_invoice_operation</c> and
/// <c>ops.request_billing_subscription_operation</c> functions (the application login has no INSERT); the worker settles it. The operation id doubles as the provider idempotency key, so an attempt repeated after
/// a crash reaches the same provider session.
/// </summary>
public sealed class BillingOperation : Entity, IAccountScoped
{
    /// <summary>
    /// Attempts after which the call for a hosted link that never settled is given up as <see cref="BillingOperationStatus.Unknown"/>.
    /// A link moves no money and changes nothing; every other operation is asked about until its outcome is known
    /// (<see cref="ResolvesByAsking"/>).
    /// </summary>
    public const int MaxAttempts = 5;

    /// <summary>How long a worker claim holds an operation before another pass may take it.</summary>
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(2);

    /// <summary>How long a settled hosted link is handed out. The provider's own links are short-lived too.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How long a payment attempt, or a change of the subscription, with no known result is shown as pending and answers a further
    /// request. The provider reports the result within moments; past this the person may ask again, and the provider still charges
    /// an invoice only once.
    /// </summary>
    public static readonly TimeSpan SettlementWait = TimeSpan.FromHours(1);

    /// <summary>The longest wait between two attempts.</summary>
    public static readonly TimeSpan LongestWait = TimeSpan.FromHours(1);

    public Guid AccountId { get; private set; }
    public Guid OriginWorkspaceId { get; private set; }
    public Guid RequestedBy { get; private set; }
    public BillingOperationKind Kind { get; private set; }
    public Guid? PlanId { get; private set; }
    public string? PlanFamily { get; private set; }

    /// <summary>The invoice an <see cref="BillingOperationKind.InvoicePayment"/> or <see cref="BillingOperationKind.InvoiceDocument"/> is about.</summary>
    public Guid? InvoiceId { get; private set; }

    /// <summary>The subscription a <see cref="BillingOperationKind.SubscriptionCancel"/> or <see cref="BillingOperationKind.SubscriptionResume"/> is about.</summary>
    public Guid? SubscriptionId { get; private set; }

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

    /// <summary>
    /// True for an operation that moves money or changes the subscription: it is never given up with an unknown outcome. It stays
    /// Pending, which also keeps a second request from being made, until the provider says what happened.
    /// </summary>
    public bool ResolvesByAsking => Kind is not (BillingOperationKind.Checkout or BillingOperationKind.Portal or BillingOperationKind.InvoiceDocument);

    private BillingOperation() { }

    public static BillingOperation Create(
        Guid id, Guid accountId, Guid workspaceId, Guid requestedBy, BillingOperationKind kind,
        Guid? planId, string? planFamily, DateTimeOffset requestedAt, Guid? invoiceId = null, Guid? subscriptionId = null)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotEmpty(requestedBy);
        if (kind == BillingOperationKind.Checkout)
        {
            Guard.NotEmpty(planId ?? Guid.Empty);
            Guard.NotNullOrWhiteSpace(planFamily);
        }
        if (kind is BillingOperationKind.InvoicePayment or BillingOperationKind.InvoiceDocument)
            Guard.NotEmpty(invoiceId ?? Guid.Empty);
        if (kind is BillingOperationKind.SubscriptionCancel or BillingOperationKind.SubscriptionResume
            or BillingOperationKind.PlanDowngrade or BillingOperationKind.PlanDowngradeCancel)
            Guard.NotEmpty(subscriptionId ?? Guid.Empty);
        if (kind == BillingOperationKind.PlanDowngrade)
        {
            Guard.NotEmpty(planId ?? Guid.Empty);
            Guard.NotNullOrWhiteSpace(planFamily);
        }

        return new BillingOperation(
            id, accountId, workspaceId, requestedBy, kind, planId, planFamily, requestedAt, invoiceId, subscriptionId);
    }

    private BillingOperation(
        Guid id, Guid accountId, Guid workspaceId, Guid requestedBy, BillingOperationKind kind,
        Guid? planId, string? planFamily, DateTimeOffset requestedAt, Guid? invoiceId, Guid? subscriptionId) : base(id)
    {
        AccountId = accountId;
        OriginWorkspaceId = workspaceId;
        RequestedBy = requestedBy;
        Kind = kind;
        PlanId = planId;
        PlanFamily = planFamily?.Trim().ToLowerInvariant();
        InvoiceId = invoiceId;
        SubscriptionId = subscriptionId;
        Status = BillingOperationStatus.Pending;
        RequestedAt = requestedAt;
    }

    /// <summary>The hosted link, only while the operation succeeded and the link is still fresh.</summary>
    public string? LinkAt(DateTimeOffset now) =>
        Status == BillingOperationStatus.Succeeded && ExpiresAt is { } expires && now < expires ? ResultUrl : null;

    /// <summary>
    /// True while a payment attempt of an unpaid invoice has no known result: it was not made yet, the provider took it, or nobody
    /// knows whether it did. A failure the provider reported after the request ends the wait.
    /// </summary>
    public bool AwaitsSettlement(DateTimeOffset? lastPaymentFailedAt, DateTimeOffset now)
    {
        if (Kind != BillingOperationKind.InvoicePayment) return false;
        if (Status == BillingOperationStatus.Pending) return true;
        return (Status == BillingOperationStatus.Unknown || Status == BillingOperationStatus.Succeeded && ResultUrl is null)
            && now < RequestedAt + SettlementWait
            && !(lastPaymentFailedAt >= RequestedAt);
    }

    /// <summary>
    /// True while a request to cancel or to resume <paramref name="subscription"/> has no known result: the provider was not asked
    /// yet, or it took the request (or may have) and has not reported the change. Any change of the cancel flag after the request
    /// ends the wait.
    /// </summary>
    public bool AwaitsCancellationChange(Subscription subscription, DateTimeOffset now)
    {
        if (Kind is not (BillingOperationKind.SubscriptionCancel or BillingOperationKind.SubscriptionResume)
            || SubscriptionId != subscription.Id)
            return false;
        if (Status == BillingOperationStatus.Pending) return true;
        return Status is BillingOperationStatus.Unknown or BillingOperationStatus.Succeeded
            && now < RequestedAt + SettlementWait
            && subscription.CancelAtPeriodEnd != (Kind == BillingOperationKind.SubscriptionCancel)
            && !(subscription.CancellationChangedAt >= RequestedAt);
    }

    /// <summary>
    /// Takes the operation for one provider attempt. Returns false when it is settled or leased to another pass. An operation
    /// that used every attempt without a settled answer becomes Unknown instead of being tried again.
    /// </summary>
    public bool TryClaim(DateTimeOffset now)
    {
        if (Status != BillingOperationStatus.Pending || LeaseUntil is { } lease && lease > now) return false;
        if (Attempts >= MaxAttempts && !ResolvesByAsking)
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
        if (Attempts >= MaxAttempts && !ResolvesByAsking)
        {
            MarkUnknown(now);
            return;
        }

        LeaseUntil = now + TimeSpan.FromSeconds(Math.Min(15d * Attempts * Attempts, LongestWait.TotalSeconds));
    }

    /// <summary>
    /// The provider settled the request. Every kind ends with a hosted link, except a payment attempt or a change of the
    /// subscription the provider accepted: those have nothing to open, and the invoice is paid, or the subscription changes, only
    /// when the provider reports it. A payment attempt with a link means the person must finish it on the provider's page.
    /// </summary>
    public void MarkSucceeded(string? url, DateTimeOffset now)
    {
        if (Status != BillingOperationStatus.Pending) return;
        if (Kind is BillingOperationKind.Checkout or BillingOperationKind.Portal or BillingOperationKind.InvoiceDocument) Guard.NotNullOrWhiteSpace(url);
        Status = BillingOperationStatus.Succeeded;
        ResultUrl = url;
        ExpiresAt = url is null ? null : now + LinkLifetime;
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
