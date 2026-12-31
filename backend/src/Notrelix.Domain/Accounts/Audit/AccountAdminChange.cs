namespace Notrelix.Domain.Accounts.Audit;

/// <summary>Append-only. The summary never holds a secret: names, domains and on/off only.</summary>
public sealed class AccountAdminChange : Entity, IAccountScoped
{
    public const int MaxSummaryLength = 500;

    public Guid AccountId { get; private set; }
    public string Kind { get; private set; } = null!;
    public Guid? ActorUserId { get; private set; }

    /// <summary>Who acted when no person of the account did: one of <see cref="AccountAdminChangeSources"/>, or null.</summary>
    public string? ActorSource { get; private set; }
    public string Summary { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }

    private AccountAdminChange() : base() { }

    public static AccountAdminChange Record(
        Guid accountId, string kind, Guid? actorUserId, string summary, DateTimeOffset occurredAt, string? actorSource = null)
    {
        Guard.NotEmpty(accountId);
        Guard.NotNullOrWhiteSpace(kind);
        if (!AccountAdminChangeKinds.IsKnown(kind))
            throw new ArgumentException($"'{kind}' is not an Account administration change.", nameof(kind));

        var text = summary ?? string.Empty;
        return new AccountAdminChange
        {
            AccountId = accountId,
            Kind = kind,
            ActorUserId = actorUserId,
            ActorSource = actorSource,
            Summary = text.Length > MaxSummaryLength ? text[..MaxSummaryLength] : text,
            OccurredAt = occurredAt,
        };
    }
}

/// <summary>The actors of an account change that are not people of the account.</summary>
public static class AccountAdminChangeSources
{
    public const string PaymentProvider = "PaymentProvider";
    public const string Operator = "Operator";
}

public static class AccountAdminChangeKinds
{
    public const string AccountRenamed = "AccountRenamed";
    public const string AccountLegalNameChanged = "AccountLegalNameChanged";
    public const string MfaRequirementChanged = "MfaRequirementChanged";
    public const string SsoRequirementChanged = "SsoRequirementChanged";
    public const string SsoProviderSaved = "SsoProviderSaved";
    public const string SsoProviderRemoved = "SsoProviderRemoved";
    public const string SsoDomainAdded = "SsoDomainAdded";
    public const string SsoDomainVerified = "SsoDomainVerified";
    public const string SsoDomainRemoved = "SsoDomainRemoved";
    public const string MemberRoleChanged = "MemberRoleChanged";
    public const string OwnershipTransferred = "OwnershipTransferred";
    public const string MemberSuspended = "MemberSuspended";
    public const string MemberReactivated = "MemberReactivated";
    public const string MemberRemoved = "MemberRemoved";
    public const string InvitationCreated = "InvitationCreated";
    public const string InvitationRevoked = "InvitationRevoked";
    public const string InvitationAccepted = "InvitationAccepted";
    public const string InvitationsExpired = "InvitationsExpired";
    public const string AccountClosed = "AccountClosed";
    public const string AccountReopened = "AccountReopened";
    public const string DefaultRegionChanged = "DefaultRegionChanged";
    public const string RouteChanged = "RouteChanged";
    public const string DomainAutoJoinChanged = "DomainAutoJoinChanged";
    public const string MemberAutoJoined = "MemberAutoJoined";
    public const string DirectoryTokenIssued = "DirectoryTokenIssued";
    public const string DirectoryTokenRevoked = "DirectoryTokenRevoked";
    public const string DirectorySettingsChanged = "DirectorySettingsChanged";
    public const string DirectoryMemberProvisioned = "DirectoryMemberProvisioned";
    public const string DirectoryMemberDeprovisioned = "DirectoryMemberDeprovisioned";
    public const string DirectoryWorkspaceProvisioned = "DirectoryWorkspaceProvisioned";
    public const string BillingCustomerCreated = "BillingCustomerCreated";
    public const string BillingSubscriptionChanged = "BillingSubscriptionChanged";
    public const string BillingInvoiceChanged = "BillingInvoiceChanged";
    public const string BillingInvoicePaymentRequested = "BillingInvoicePaymentRequested";
    public const string BillingInvoiceDocumentRequested = "BillingInvoiceDocumentRequested";
    public const string BillingCancellationRequested = "BillingCancellationRequested";
    public const string BillingResumeRequested = "BillingResumeRequested";
    public const string BillingDowngradeRequested = "BillingDowngradeRequested";
    public const string BillingDowngradeCancelRequested = "BillingDowngradeCancelRequested";
    public const string BillingPaymentMethodChanged = "BillingPaymentMethodChanged";
    public const string BillingCheckoutRequested = "BillingCheckoutRequested";
    public const string BillingPortalRequested = "BillingPortalRequested";
    public const string BillingSalesRequested = "BillingSalesRequested";
    public const string BillingInvoiceProfileChanged = "BillingInvoiceProfileChanged";

    /// <summary>The changes about money: only a reader who holds ViewBilling is shown them.</summary>
    public static readonly IReadOnlyList<string> Billing =
    [
        BillingCustomerCreated, BillingSubscriptionChanged, BillingInvoiceChanged, BillingInvoicePaymentRequested,
        BillingInvoiceDocumentRequested, BillingCancellationRequested, BillingResumeRequested, BillingDowngradeRequested, BillingDowngradeCancelRequested,
        BillingPaymentMethodChanged, BillingCheckoutRequested, BillingPortalRequested, BillingSalesRequested,
        BillingInvoiceProfileChanged,
    ];

    public static readonly IReadOnlyList<string> All =
    [
        AccountRenamed, AccountLegalNameChanged, MfaRequirementChanged, SsoRequirementChanged, SsoProviderSaved, SsoProviderRemoved,
        SsoDomainAdded, SsoDomainVerified, SsoDomainRemoved,
        MemberRoleChanged, OwnershipTransferred, MemberSuspended, MemberReactivated, MemberRemoved, InvitationCreated, InvitationRevoked, InvitationAccepted, InvitationsExpired, AccountClosed, AccountReopened, DefaultRegionChanged, RouteChanged, DomainAutoJoinChanged, MemberAutoJoined, BillingCustomerCreated, BillingSubscriptionChanged,
        BillingInvoiceChanged, BillingInvoicePaymentRequested, BillingInvoiceDocumentRequested,
        BillingCancellationRequested, BillingResumeRequested, BillingDowngradeRequested, BillingDowngradeCancelRequested,
        BillingPaymentMethodChanged, BillingCheckoutRequested, BillingPortalRequested, BillingSalesRequested,
        BillingInvoiceProfileChanged,
    ];

    public static bool IsKnown(string kind) => All.Contains(kind, StringComparer.Ordinal);
}
