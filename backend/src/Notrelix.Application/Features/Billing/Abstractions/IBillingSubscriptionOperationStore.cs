using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Abstractions;

/// <summary>The stored request to end or keep the subscription (or the one that answered). The operation is null when nothing was stored.</summary>
public sealed record RecordedSubscriptionOperation(
    BillingOperationRequestOutcome Outcome, Guid? OperationId, BillingOperationStatus Status);

/// <summary>
/// Stores a request to end the account's subscription with its period, or to keep it, with its audit row, through the owner-defined
/// <c>ops.request_billing_subscription_operation</c> function (migration 052) in the request's scope. No provider call is made here
/// and the subscription does not change here.
/// </summary>
public interface IBillingSubscriptionOperationStore
{
    Task<RecordedSubscriptionOperation> RecordAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid operationId, BillingOperationKind kind, long expectedVersion,
        DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// A move to a lower plan (<paramref name="planCode"/>) or its withdrawal, through
    /// <c>ops.request_billing_plan_change_operation</c> (migration 062).
    /// </summary>
    Task<RecordedSubscriptionOperation> RecordPlanChangeAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid operationId, BillingOperationKind kind, string? planCode,
        long expectedVersion, DateTimeOffset at, CancellationToken cancellationToken);
}
