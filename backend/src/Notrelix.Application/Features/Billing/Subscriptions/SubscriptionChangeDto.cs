using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Operations;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Subscriptions;

/// <summary>
/// The body of a request to end or keep the subscription. The person chooses the operation id, which makes a repeat safe, and
/// names the version of the subscription they saw.
/// </summary>
public sealed record SubscriptionChangeBody(Guid OperationId, long ExpectedVersion);

/// <summary>
/// The answer to a request to end or keep the subscription. <see cref="Operation"/> is what to poll; it is null, and
/// <see cref="AlreadyInPlace"/> true, when the subscription was already as asked and nothing was sent to the payment provider.
/// </summary>
public sealed record SubscriptionChangeDto(bool AlreadyInPlace, BillingOperationDto? Operation);

/// <summary>The body of a request to move to a lower plan at the period end.</summary>
public sealed record DowngradeBody(Guid OperationId, long ExpectedVersion, string PlanCode);

/// <summary>What the cancel and the resume commands share: they differ only in the change they ask for.</summary>
internal static class SubscriptionChangeRequest
{
    public static async Task<Result<SubscriptionChangeDto>> RecordAsync(
        IBillingSubscriptionOperationStore store, ICurrentRequestContext requestContext, IDateTimeProvider clock,
        Guid workspaceId, Guid operationId, BillingOperationKind kind, long expectedVersion, CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty) return MissingId;

        var stored = await store.RecordAsync(
            requestContext.RequireAccountId(), workspaceId, requestContext.UserId, operationId, kind, expectedVersion, clock.UtcNow,
            cancellationToken);
        return Answer(stored, kind);
    }

    public static async Task<Result<SubscriptionChangeDto>> RecordPlanChangeAsync(
        IBillingSubscriptionOperationStore store, ICurrentRequestContext requestContext, IDateTimeProvider clock,
        Guid workspaceId, Guid operationId, BillingOperationKind kind, string? planCode, long expectedVersion,
        CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty) return MissingId;
        if (kind == BillingOperationKind.PlanDowngrade && string.IsNullOrWhiteSpace(planCode))
            return Result<SubscriptionChangeDto>.Failure(BillingOperationDto.Rejected(BillingOperationRequestOutcome.NotALowerPlan).TypedErrors);

        var stored = await store.RecordPlanChangeAsync(
            requestContext.RequireAccountId(), workspaceId, requestContext.UserId, operationId, kind, planCode, expectedVersion,
            clock.UtcNow, cancellationToken);
        return Answer(stored, kind);
    }

    private static Result<SubscriptionChangeDto> MissingId => Result<SubscriptionChangeDto>.Failure(new ApplicationError(
        "billing.operation.invalid", "An operation id is required.", ApplicationErrorType.Validation));

    private static Result<SubscriptionChangeDto> Answer(RecordedSubscriptionOperation stored, BillingOperationKind kind) =>
        stored switch
        {
            { Outcome: BillingOperationRequestOutcome.Unchanged } =>
                Result<SubscriptionChangeDto>.Success(new SubscriptionChangeDto(true, null)),
            { Outcome: BillingOperationRequestOutcome.Accepted or BillingOperationRequestOutcome.Existing, OperationId: { } id } =>
                Result<SubscriptionChangeDto>.Success(new SubscriptionChangeDto(false, BillingOperationDto.Pending(id, kind, stored.Status))),
            _ => Result<SubscriptionChangeDto>.Failure(BillingOperationDto.Rejected(stored.Outcome).TypedErrors),
        };
}
