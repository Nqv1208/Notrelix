using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Operations.Commands.OpenBillingPortal;

/// <summary>
/// Accepts the opening of the provider's billing portal for the account and returns the operation to poll. The portal link is
/// short-lived, is never logged, and is handed only to a caller who may read billing; a caller who may not gets the same
/// not-found answer as a stranger. An account with no provider customer has no portal yet.
/// </summary>
public record OpenBillingPortalCommand(Guid WorkspaceId, Guid OperationId)
    : ICommand<Result<BillingOperationDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed record OpenBillingPortalBody(Guid OperationId);

public sealed class OpenBillingPortalCommandHandler(
    IBillingOperationRequestStore store,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<OpenBillingPortalCommand, Result<BillingOperationDto>>
{
    public async Task<Result<BillingOperationDto>> Handle(OpenBillingPortalCommand request, CancellationToken cancellationToken)
    {
        if (request.OperationId == Guid.Empty)
            return Result<BillingOperationDto>.Failure(new ApplicationError(
                "billing.operation.invalid", "An operation id is required.", ApplicationErrorType.Validation));

        var stored = await store.RecordAsync(
            requestContext.RequireAccountId(), request.WorkspaceId, requestContext.UserId, request.OperationId,
            BillingOperationKind.Portal, null, clock.UtcNow, cancellationToken);

        return stored.Outcome is BillingOperationRequestOutcome.Accepted or BillingOperationRequestOutcome.Existing
            ? Result<BillingOperationDto>.Success(BillingOperationDto.Pending(stored.OperationId, BillingOperationKind.Portal, stored.Status))
            : BillingOperationDto.Rejected(stored.Outcome);
    }
}
