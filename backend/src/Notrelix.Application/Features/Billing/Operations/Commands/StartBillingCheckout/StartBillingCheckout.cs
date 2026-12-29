using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Operations.Commands.StartBillingCheckout;

/// <summary>
/// Accepts a checkout of a paid plan (by its catalog code; the newest active revision is bought) for the account and returns the operation to poll. Only the operation is stored: a worker
/// makes the provider call later, outside the request, and the hosted link is read through the operation (see
/// <c>GetBillingOperationQuery</c>). The operation id is chosen by the caller and is the idempotency key: a repeat of the same
/// request, or a second click while one is pending, returns the same operation and creates no second provider session. An account
/// that already has a provider subscription changes it in the portal. Only who may read billing may start it (the Owner, or a
/// role the Owner gave that right); no manage-billing permission exists before delegated managers.
/// </summary>
public record StartBillingCheckoutCommand(Guid WorkspaceId, Guid OperationId, string? PlanCode)
    : ICommand<Result<BillingOperationDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed record StartBillingCheckoutBody(Guid OperationId, string? PlanCode);

public sealed class StartBillingCheckoutCommandHandler(
    IBillingOperationRequestStore store,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<StartBillingCheckoutCommand, Result<BillingOperationDto>>
{
    public async Task<Result<BillingOperationDto>> Handle(StartBillingCheckoutCommand request, CancellationToken cancellationToken)
    {
        var planCode = request.PlanCode?.Trim().ToLowerInvariant();
        if (request.OperationId == Guid.Empty || string.IsNullOrEmpty(planCode))
            return Result<BillingOperationDto>.Failure(new ApplicationError(
                "billing.operation.invalid", "An operation id and a plan are required.", ApplicationErrorType.Validation));

        var stored = await store.RecordAsync(
            requestContext.RequireAccountId(), request.WorkspaceId, requestContext.UserId, request.OperationId,
            BillingOperationKind.Checkout, planCode, clock.UtcNow, cancellationToken);

        return stored.Outcome is BillingOperationRequestOutcome.Accepted or BillingOperationRequestOutcome.Existing
            ? Result<BillingOperationDto>.Success(BillingOperationDto.Pending(stored.OperationId, BillingOperationKind.Checkout, stored.Status))
            : BillingOperationDto.Rejected(stored.Outcome);
    }
}
