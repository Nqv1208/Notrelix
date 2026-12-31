using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Application.Features.Billing.InvoiceProfiles.Commands.SaveInvoiceProfile;

namespace Notrelix.Application.Features.Billing.InvoiceProfiles.Queries.GetInvoiceProfile;

public record GetInvoiceProfileQuery(Guid WorkspaceId)
    : IQuery<Result<InvoiceProfileDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.plan"), WorkspaceId, WorkspaceId);
}

public sealed class GetInvoiceProfileQueryHandler(
    IInvoiceProfileStore store,
    ICurrentRequestContext requestContext,
    IExecutionContextReader executionContext,
    IRequestDescriptorRegistry descriptors,
    IAccessFactsProvider facts,
    IAccessPolicyEvaluator policy)
    : IRequestHandler<GetInvoiceProfileQuery, Result<InvoiceProfileDto>>
{
    public async Task<Result<InvoiceProfileDto>> Handle(GetInvoiceProfileQuery request, CancellationToken cancellationToken)
    {
        var stored = await store.FindAsync(requestContext.RequireAccountId(), cancellationToken);
        return Result<InvoiceProfileDto>.Success(new InvoiceProfileDto(
            stored?.Fields, stored?.Version ?? 0, await CanManageAsync(request.WorkspaceId, cancellationToken)));
    }

    // The same decision the pipeline gives the save.
    private async Task<bool> CanManageAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        var context = executionContext.Snapshot
            ?? throw new SecurityMisconfigurationException("Execution context is not resolved for reading invoice details.");
        var probe = new SaveInvoiceProfileCommand(workspaceId, "", null, "", "", "", "", 0);
        var descriptor = descriptors.GetRequired(typeof(SaveInvoiceProfileCommand));
        var known = await facts.ResolveAsync(descriptor, context, probe, cancellationToken);
        return policy.Evaluate(descriptor, context, known, probe).Kind == AccessDecisionKind.Allowed;
    }
}
