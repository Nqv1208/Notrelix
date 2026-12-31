using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Subscriptions.Commands.CancelDowngrade;

/// <summary>Takes back a scheduled move to a lower plan before the period ends, so the subscription stays as it is.</summary>
public sealed record CancelDowngradeCommand(Guid WorkspaceId, Guid OperationId, long ExpectedVersion)
    : ICommand<Result<SubscriptionChangeDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class CancelDowngradeCommandHandler(
    IBillingSubscriptionOperationStore store, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    : IRequestHandler<CancelDowngradeCommand, Result<SubscriptionChangeDto>>
{
    public Task<Result<SubscriptionChangeDto>> Handle(CancelDowngradeCommand request, CancellationToken cancellationToken) =>
        SubscriptionChangeRequest.RecordPlanChangeAsync(
            store, requestContext, clock, request.WorkspaceId, request.OperationId, BillingOperationKind.PlanDowngradeCancel,
            null, request.ExpectedVersion, cancellationToken);
}
