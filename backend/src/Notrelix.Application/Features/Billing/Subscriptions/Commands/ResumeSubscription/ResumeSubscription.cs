using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Domain.Billing.Operations;

namespace Notrelix.Application.Features.Billing.Subscriptions.Commands.ResumeSubscription;

/// <summary>
/// Takes back a scheduled end of the subscription before its period is over, so it renews as before. It works like the request to
/// cancel: the answer is an operation to poll, and the scheduled end disappears only when the payment provider reports it. A
/// subscription that has already ended cannot be resumed.
/// </summary>
public sealed record ResumeSubscriptionCommand(Guid WorkspaceId, Guid OperationId, long ExpectedVersion)
    : ICommand<Result<SubscriptionChangeDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class ResumeSubscriptionCommandHandler(
    IBillingSubscriptionOperationStore store, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    : IRequestHandler<ResumeSubscriptionCommand, Result<SubscriptionChangeDto>>
{
    public Task<Result<SubscriptionChangeDto>> Handle(ResumeSubscriptionCommand request, CancellationToken cancellationToken) =>
        SubscriptionChangeRequest.RecordAsync(
            store, requestContext, clock, request.WorkspaceId, request.OperationId, BillingOperationKind.SubscriptionResume,
            request.ExpectedVersion, cancellationToken);
}
