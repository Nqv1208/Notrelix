using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Application.Features.Billing.PaymentMethods.Commands.StartPaymentMethodSetup;

namespace Notrelix.Application.Features.Billing.PaymentMethods.Queries.ListPaymentMethods;

/// <summary>
/// The cards the account has on file, default first, with what needs attention (an expiring, expired or declined card). Only
/// who holds ViewBilling reads it (the Owner; a custom role may add the right). The answer says whether the caller may also
/// change the cards, decided the way the pipeline decides the change itself, so the page never offers what would be refused.
/// </summary>
public record ListPaymentMethodsQuery(Guid WorkspaceId)
    : IQuery<Result<PaymentMethodsDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class ListPaymentMethodsQueryHandler(
    IPaymentMethodStore store,
    ICurrentRequestContext requestContext,
    IDateTimeProvider clock,
    IExecutionContextReader executionContext,
    IRequestDescriptorRegistry descriptors,
    IAccessFactsProvider facts,
    IAccessPolicyEvaluator policy)
    : IRequestHandler<ListPaymentMethodsQuery, Result<PaymentMethodsDto>>
{
    public async Task<Result<PaymentMethodsDto>> Handle(ListPaymentMethodsQuery request, CancellationToken cancellationToken)
    {
        var methods = await store.ListAsync(requestContext.RequireAccountId(), request.WorkspaceId, cancellationToken);
        return Result<PaymentMethodsDto>.Success(PaymentMethodMapper.ToDto(
            methods, clock.UtcNow, await CanManageAsync(request.WorkspaceId, cancellationToken)));
    }

    // The same decision the pipeline gives the add: ManageBilling on this workspace.
    private async Task<bool> CanManageAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var context = executionContext.Snapshot
            ?? throw new SecurityMisconfigurationException("Execution context is not resolved for listing payment methods.");
        var probe = new StartPaymentMethodSetupCommand(workspaceId);
        var descriptor = descriptors.GetRequired(typeof(StartPaymentMethodSetupCommand));
        var known = await facts.ResolveAsync(descriptor, context, probe, cancellationToken);
        return policy.Evaluate(descriptor, context, known, probe).Kind == AccessDecisionKind.Allowed;
    }
}
