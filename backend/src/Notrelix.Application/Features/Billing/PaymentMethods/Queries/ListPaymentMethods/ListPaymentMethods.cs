using Notrelix.Application.Common.Models;

namespace Notrelix.Application.Features.Billing.PaymentMethods.Queries.ListPaymentMethods;

/// <summary>
/// The cards the account has on file, default first, with what needs attention (an expiring, expired or declined card). Only
/// who holds ViewBilling reads it (the Owner; a custom role may add the right).
/// </summary>
public record ListPaymentMethodsQuery(Guid WorkspaceId)
    : IQuery<Result<PaymentMethodsDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class ListPaymentMethodsQueryHandler(
    IPaymentMethodStore store, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    : IRequestHandler<ListPaymentMethodsQuery, Result<PaymentMethodsDto>>
{
    public async Task<Result<PaymentMethodsDto>> Handle(ListPaymentMethodsQuery request, CancellationToken cancellationToken)
    {
        var methods = await store.ListAsync(requestContext.RequireAccountId(), request.WorkspaceId, cancellationToken);
        return Result<PaymentMethodsDto>.Success(PaymentMethodMapper.ToDto(methods, clock.UtcNow));
    }
}
