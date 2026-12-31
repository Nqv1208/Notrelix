using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Abstractions;

public enum BillingOperationRequestOutcome
{
    /// <summary>A new operation was stored.</summary>
    Accepted,

    /// <summary>The same operation, or an equivalent one still pending, answered the request. Nothing new was stored.</summary>
    Existing,

    /// <summary>The operation id is already used for a different request. Nothing was stored.</summary>
    IdConflict,

    /// <summary>The account already has a provider subscription: a change goes through the portal, not a new checkout.</summary>
    AlreadySubscribed,

    /// <summary>The plan code names no active self-serve paid plan, so it cannot be bought online.</summary>
    NotPurchasable,

    /// <summary>The account has no provider customer yet, so there is no portal to open.</summary>
    NoCustomer,

    /// <summary>The account has no such invoice. An invoice of another account gets the same answer.</summary>
    InvoiceNotFound,

    /// <summary>The invoice is paid or void, so there is nothing to pay.</summary>
    InvoiceNotPayable,

    /// <summary>The subscription is already as asked. Nothing was stored.</summary>
    Unchanged,

    /// <summary>The opposite change was asked for and has no known result yet. Nothing was stored.</summary>
    ChangePending,

    /// <summary>The subscription changed since the person read it. Nothing was stored.</summary>
    StaleVersion,

    /// <summary>The account has no running subscription that the payment provider bills, so there is nothing to end or keep.</summary>
    SubscriptionNotManaged,

    /// <summary>The subscription ends with its period, so there is no next period to move to a lower plan.</summary>
    SubscriptionEnding,

    /// <summary>The plan named is not a lower paid plan of the one the account is on.</summary>
    NotALowerPlan
}

/// <summary>The stored operation (or the one that answered), with its plan family when it is a checkout.</summary>
public sealed record RecordedBillingOperation(
    BillingOperationRequestOutcome Outcome, Guid OperationId, BillingOperationStatus Status, string? PlanFamily);

/// <summary>
/// Stores a billing operation at request time. The application login cannot insert into the table: the implementation calls the
/// owner-defined <c>ops.request_billing_operation</c> function (migration 044) in the request's scope. No provider call is made
/// here; a worker does that later.
/// </summary>
public interface IBillingOperationRequestStore
{
    Task<RecordedBillingOperation> RecordAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid operationId, BillingOperationKind kind, string? planCode,
        DateTimeOffset at, CancellationToken cancellationToken);
}
