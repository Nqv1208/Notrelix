using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;
using Notrelix.Application.Features.Billing.Plans;

namespace Notrelix.Application.Features.Billing.Sales.Commands.RequestEnterpriseContact;

/// <summary>The stored request: when it was made. <see cref="AlreadyRequested"/> is true when an earlier open request answered this call.</summary>
public sealed record SalesRequestDto(DateTimeOffset RequestedAt, bool AlreadyRequested);

/// <summary>
/// Asks sales to contact the account about its contract-priced plan. Only who may read billing may ask (Owner, or a role
/// the Owner gave that right). An account holds one open request: a retry or a second click returns it and stores nothing.
/// Delivery to a mailbox is not part of this command: the platform operator reads the stored requests.
/// </summary>
[IdempotencyOperation("billing.sales.request-enterprise-contact.v1")]
public record RequestEnterpriseContactCommand(Guid WorkspaceId)
    : ICommand<Result<SalesRequestDto>>, IWriteRequest, IAuthenticatedRequest, IWorkspaceRequest, IRequirePermission, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.ManageBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class RequestEnterpriseContactCommandHandler(
    ISalesRequestStore store,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<RequestEnterpriseContactCommand, Result<SalesRequestDto>>
{
    /// <summary>An open request answers any new one for this long; after it, a new request is stored.</summary>
    public const int OpenWindowDays = 30;

    public async Task<Result<SalesRequestDto>> Handle(RequestEnterpriseContactCommand request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        var stored = await store.RecordOnceAsync(
            accountId, request.WorkspaceId, requestContext.UserId, BillingPlanCatalogReader.ContractFamily, clock.UtcNow, OpenWindowDays, cancellationToken);
        return Result<SalesRequestDto>.Success(new SalesRequestDto(stored.RequestedAt, !stored.Created));
    }
}
