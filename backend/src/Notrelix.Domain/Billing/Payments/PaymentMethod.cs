using Notrelix.Domain.Billing.Payments.Events;

namespace Notrelix.Domain.Billing.Payments;

public class PaymentMethod : AggregateRoot, IWorkspaceScoped
{
    public Guid AccountId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public PaymentProvider Provider { get; private set; }
    public string ProviderMethodId { get; private set; } = null!;
    public string Last4 { get; private set; } = null!;
    public string Brand { get; private set; } = null!;
    public int ExpiryMonth { get; private set; }
    public int ExpiryYear { get; private set; }
    /// <summary>When a charge on this method last failed; cleared by the next successful charge.</summary>
    public DateTimeOffset? DeclinedAt { get; private set; }
    /// <summary>The last notice sent about this method (what it was about and for which period), so one period gets one notice.</summary>
    public string? NoticeKey { get; private set; }
    public PaymentMethodStatus Status { get; private set; }
    public bool IsDefault { get; private set; }

    private PaymentMethod() : base() { }

    public static PaymentMethod Create(Guid accountId, Guid workspaceId, PaymentProvider provider, string providerMethodId, string last4, string brand, int expiryMonth, int expiryYear, Guid createdBy, DateTimeOffset createdAt, bool isDefault = false)
    {
        Guard.NotEmpty(accountId);
        Guard.NotEmpty(workspaceId);
        Guard.NotNullOrWhiteSpace(providerMethodId);
        Guard.NotEmpty(createdBy);

        var method = new PaymentMethod
        {
            AccountId = accountId,
            WorkspaceId = workspaceId,
            Provider = provider,
            ProviderMethodId = providerMethodId,
            Last4 = last4,
            Brand = brand,
            ExpiryMonth = expiryMonth,
            ExpiryYear = expiryYear,
            Status = PaymentMethodStatus.Active,
            IsDefault = isDefault
        };

        method.SetAuditOnCreate(createdBy, createdAt);
        method.RaiseDomainEvent(new PaymentMethodAddedDomainEvent(accountId, workspaceId, method.Id, provider, last4, brand, createdAt));
        return method;
    }

    public void SetAsDefault(Guid updatedBy, DateTimeOffset updatedAt)
    {
        Guard.NotEmpty(updatedBy);
        if (IsDefault) return;

        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        IsDefault = true;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    public void UnsetAsDefault(Guid updatedBy, DateTimeOffset updatedAt)
    {
        Guard.NotEmpty(updatedBy);
        if (!IsDefault) return;

        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        IsDefault = false;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    public void Deactivate(Guid updatedBy, DateTimeOffset updatedAt)
    {
        Guard.NotEmpty(updatedBy);
        if (Status == PaymentMethodStatus.Expired) return;

        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        Status = PaymentMethodStatus.Expired;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    public void Reactivate(Guid updatedBy, DateTimeOffset updatedAt)
    {
        Guard.NotEmpty(updatedBy);
        if (Status == PaymentMethodStatus.Active) return;

        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        Status = PaymentMethodStatus.Active;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>Takes the method out of use. The row stays as history; a removed method is never reactivated.</summary>
    public void Remove(Guid updatedBy, DateTimeOffset updatedAt)
    {
        Guard.NotEmpty(updatedBy);
        if (Status == PaymentMethodStatus.Removed) return;

        var pending = PrepareAuditUpdate(updatedBy, updatedAt);
        Status = PaymentMethodStatus.Removed;
        IsDefault = false;
        ApplyAuditUpdate(pending);
        IncrementVersion();
    }

    /// <summary>The state a person is warned about, at <paramref name="now"/>; see <see cref="PaymentMethodWarnings"/>.</summary>
    public PaymentMethodWarning WarningAt(DateTimeOffset now) =>
        Status == PaymentMethodStatus.Removed ? PaymentMethodWarning.None : PaymentMethodWarnings.Evaluate(ExpiryMonth, ExpiryYear, DeclinedAt, now);
}
