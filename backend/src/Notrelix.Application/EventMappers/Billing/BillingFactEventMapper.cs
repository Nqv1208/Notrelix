using Notrelix.Application.Events.Billing;
using Notrelix.Domain.Billing.Entitlements.Events;
using Notrelix.Domain.Billing.Payments.Events;

namespace Notrelix.Application.EventMappers.Billing;

/// <summary>Publishes what changed about grants and invoices as public facts (outbox, same transaction as the change).</summary>
public sealed class BillingFactEventMapper : IIntegrationEventMapper
{
    public IReadOnlyList<IntegrationEventMapping> Map(IDomainEvent domainEvent)
    {
        IntegrationEvent? fact = domainEvent switch
        {
            EntitlementGrantedDomainEvent e => Entitlement(e, e.AccountId, e.WorkspaceId, e.EntitlementId, e.FeatureCode, "granted"),
            EntitlementLimitChangedDomainEvent e => Entitlement(e, e.AccountId, e.WorkspaceId, e.EntitlementId, e.FeatureCode, "limit-changed"),
            EntitlementDisabledDomainEvent e => Entitlement(e, e.AccountId, e.WorkspaceId, e.EntitlementId, e.FeatureCode, "disabled"),
            EntitlementRevokedDomainEvent e => Entitlement(e, e.AccountId, e.WorkspaceId, e.EntitlementId, e.FeatureCode, "revoked"),
            EntitlementExpiredDomainEvent e => Entitlement(e, e.AccountId, e.WorkspaceId, e.EntitlementId, e.FeatureCode, "expired"),
            InvoiceIssuedDomainEvent e => Invoice(e, e.AccountId, e.WorkspaceId, e.InvoiceId, "issued"),
            InvoicePaidDomainEvent e => Invoice(e, e.AccountId, e.WorkspaceId, e.InvoiceId, "paid"),
            InvoicePaymentFailedDomainEvent e => Invoice(e, e.AccountId, e.WorkspaceId, e.InvoiceId, "payment-failed"),
            InvoiceVoidedDomainEvent e => Invoice(e, e.AccountId, e.WorkspaceId, e.InvoiceId, "voided"),
            _ => null,
        };
        return fact is null ? [] : [new IntegrationEventMapping(fact)];
    }

    private static BillingEntitlementChangedV1 Entitlement(
        IDomainEvent source, Guid accountId, Guid? workspaceId, Guid entitlementId, string featureCode, string change) =>
        new(Guid.CreateVersion7(), accountId, workspaceId, entitlementId, featureCode, change, source.EventId,
            OccurredAt: source.OccurredAt);

    private static BillingInvoiceChangedV1 Invoice(
        IDomainEvent source, Guid accountId, Guid? workspaceId, Guid invoiceId, string change) =>
        new(Guid.CreateVersion7(), accountId, workspaceId, invoiceId, change, source.EventId, OccurredAt: source.OccurredAt);
}
