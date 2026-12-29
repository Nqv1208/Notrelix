using Notrelix.Domain.Billing.Common;
namespace Notrelix.Domain.Billing.Subscriptions.Events;

/// <summary>The subscription will end at the end of its period. <c>UpdatedBy</c> is null when the payment provider reported it.</summary>
[EventName("billing.subscription-cancellation-scheduled")]
public sealed record SubscriptionCancellationScheduledDomainEvent(
    Guid AccountId,
    Guid? WorkspaceId,
    Guid SubscriptionId,
    Guid? UpdatedBy,
    DateTimeOffset OccurredAt
) : BillingAccountScopedDomainEvent(AccountId, WorkspaceId, OccurredAt);
