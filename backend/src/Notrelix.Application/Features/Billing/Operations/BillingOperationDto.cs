using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Invoices;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Operations;

/// <summary>
/// The state of a billing operation as the account sees it. <see cref="Url"/> is the provider's hosted page, present only while
/// the operation succeeded and the link is still fresh (<see cref="ExpiresAt"/>); a pending, failed or unknown operation never
/// carries one. <see cref="ErrorCode"/> is a stable code, never a provider message.
/// </summary>
public sealed record BillingOperationDto(
    Guid Id, string Kind, string Status, string? Url, DateTimeOffset? ExpiresAt, string? ErrorCode)
{
    public static BillingOperationDto From(BillingOperation operation, DateTimeOffset now)
    {
        var url = operation.LinkAt(now);
        return new BillingOperationDto(
            operation.Id, operation.Kind.ToString(), operation.Status.ToString(), url, url is null ? null : operation.ExpiresAt, operation.ErrorCode);
    }

    internal static BillingOperationDto Pending(Guid id, BillingOperationKind kind, BillingOperationStatus status) =>
        new(id, kind.ToString(), status.ToString(), null, null, null);

    internal static Result<BillingOperationDto> Rejected(BillingOperationRequestOutcome outcome) => outcome switch
    {
        BillingOperationRequestOutcome.IdConflict => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.operation.id-conflict", "This operation id is already used for another request.", ApplicationErrorType.Conflict)),
        BillingOperationRequestOutcome.AlreadySubscribed => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.operation.already-subscribed", "The account already has a subscription: change it in the billing portal.", ApplicationErrorType.Conflict)),
        BillingOperationRequestOutcome.NoCustomer => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.operation.no-customer", "The account has no payment customer yet.", ApplicationErrorType.Conflict)),
        BillingOperationRequestOutcome.InvoiceNotFound => Result<BillingOperationDto>.Failure(InvoiceErrors.NotFound),
        BillingOperationRequestOutcome.InvoiceNotPayable => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.invoice.not-payable", "This invoice has nothing left to pay.", ApplicationErrorType.Conflict)),
        BillingOperationRequestOutcome.ChangePending => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.subscription.change-pending", "An earlier change of this subscription is still being confirmed. Try again in a moment.", ApplicationErrorType.Conflict)),
        BillingOperationRequestOutcome.StaleVersion => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.subscription.stale", "The subscription changed. Reload and try again.", ApplicationErrorType.Conflict)),
        BillingOperationRequestOutcome.SubscriptionNotManaged => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.subscription.not-managed", "The account has no running subscription that can be changed here.", ApplicationErrorType.Conflict)),
        BillingOperationRequestOutcome.SubscriptionEnding => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.subscription.ending", "The subscription ends with its period. Keep it first.", ApplicationErrorType.Conflict)),
        BillingOperationRequestOutcome.NotALowerPlan => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.subscription.not-a-lower-plan", "This is not a lower paid plan of the one you are on.", ApplicationErrorType.Validation, "planCode")),
        _ => Result<BillingOperationDto>.Failure(new ApplicationError(
            "billing.operation.plan-not-purchasable", "This plan cannot be bought online.", ApplicationErrorType.Validation, "planId")),
    };
}
