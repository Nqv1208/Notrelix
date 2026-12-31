using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Subscriptions.Commands.ScheduleDowngrade;

/// <summary>
/// Asks for the subscription to move to a lower paid plan when its period ends. The account keeps its plan until then. The payment
/// provider owns the subscription, so the answer is an operation to poll and the move shows only once the provider confirmed it.
/// The operation id is the idempotency key.
/// </summary>
public sealed record ScheduleDowngradeCommand(Guid WorkspaceId, Guid OperationId, long ExpectedVersion, string PlanCode)
    : ICommand<Result<SubscriptionChangeDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class ScheduleDowngradeCommandHandler(
    IBillingSubscriptionOperationStore store, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    : IRequestHandler<ScheduleDowngradeCommand, Result<SubscriptionChangeDto>>
{
    public Task<Result<SubscriptionChangeDto>> Handle(ScheduleDowngradeCommand request, CancellationToken cancellationToken) =>
        SubscriptionChangeRequest.RecordPlanChangeAsync(
            store, requestContext, clock, request.WorkspaceId, request.OperationId, BillingOperationKind.PlanDowngrade,
            request.PlanCode, request.ExpectedVersion, cancellationToken);
}
