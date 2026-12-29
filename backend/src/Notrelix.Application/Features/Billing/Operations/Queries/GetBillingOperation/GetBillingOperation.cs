using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Abstractions;

namespace Notrelix.Application.Features.Billing.Operations.Queries.GetBillingOperation;

/// <summary>
/// Reads the state of one billing operation of the caller's account: pending, succeeded, failed or unknown. A pending operation
/// is never reported as success. An operation of another account, or an unknown id, is not found: the account scope of the
/// table hides rows of other accounts, and the permission check hides the answer from a caller who may not read billing.
/// </summary>
public record GetBillingOperationQuery(Guid WorkspaceId, Guid OperationId)
    : IQuery<Result<BillingOperationDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class GetBillingOperationQueryHandler(
    IBillingDbContext db,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock)
    : IRequestHandler<GetBillingOperationQuery, Result<BillingOperationDto>>
{
    public async Task<Result<BillingOperationDto>> Handle(GetBillingOperationQuery request, CancellationToken cancellationToken)
    {
        var accountId = requestContext.RequireAccountId();
        var operation = await db.BillingOperations
            .AsNoTracking()
            .SingleOrDefaultAsync(o => o.Id == request.OperationId && o.AccountId == accountId, cancellationToken);

        return operation is null
            ? Result<BillingOperationDto>.Failure(new ApplicationError(
                "billing.operation.not-found", "The operation was not found.", ApplicationErrorType.NotFound))
            : Result<BillingOperationDto>.Success(Shown(BillingOperationDto.From(operation, clock.UtcNow), operation.RequestedBy, requestContext.UserId));
    }

    /// <summary>
    /// The hosted checkout or portal link opens the provider's page in the name of the account, so only the person who asked for
    /// the operation is handed it; another reader of billing sees the status but never the address.
    /// </summary>
    private static BillingOperationDto Shown(BillingOperationDto dto, Guid requestedBy, Guid caller) =>
        requestedBy == caller ? dto : dto with { Url = null, ExpiresAt = null };
}
