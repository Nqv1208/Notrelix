using Notrelix.Domain.Billing.Common;
namespace Notrelix.Domain.Billing.Subscriptions.Events;

/// <summary>A scheduled cancellation was taken back before the period ended, so the subscription renews again.</summary>
[EventName("billing.subscription-cancellation-withdrawn")]
public sealed record SubscriptionCancellationWithdrawnDomainEvent(
    Guid AccountId,
    Guid? WorkspaceId,
    Guid SubscriptionId,
    Guid? UpdatedBy,
    DateTimeOffset OccurredAt
) : BillingAccountScopedDomainEvent(AccountId, WorkspaceId, OccurredAt);
