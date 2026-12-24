using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Subscriptions.Commands.CancelSubscription;

/// <summary>
/// Asks for the paid subscription of the account to end when its period ends. The account keeps its plan until then and falls to
/// the Free plan afterwards; no data is removed and nothing is refunded. The payment provider owns the subscription, so the answer
/// is an operation to poll and the subscription shows the end only when the provider reports it. The operation id is the
/// idempotency key: a repeat, or a second request while the first has no known result, returns the same operation.
/// </summary>
public sealed record CancelSubscriptionCommand(Guid WorkspaceId, Guid OperationId, long ExpectedVersion)
    : ICommand<Result<SubscriptionChangeDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class CancelSubscriptionCommandHandler(
    IBillingSubscriptionOperationStore store, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    : IRequestHandler<CancelSubscriptionCommand, Result<SubscriptionChangeDto>>
{
    public Task<Result<SubscriptionChangeDto>> Handle(CancelSubscriptionCommand request, CancellationToken cancellationToken) =>
        SubscriptionChangeRequest.RecordAsync(
            store, requestContext, clock, request.WorkspaceId, request.OperationId, BillingOperationKind.SubscriptionCancel,
            request.ExpectedVersion, cancellationToken);
}
