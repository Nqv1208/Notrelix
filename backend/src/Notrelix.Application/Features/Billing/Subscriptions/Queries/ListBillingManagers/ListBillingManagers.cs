using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Billing.Subscriptions.Queries.GetWorkspaceBillingSubscription;

namespace Notrelix.Application.Features.Billing.Subscriptions.Queries.ListBillingManagers;

/// <summary>
/// Whom to ask about billing from this workspace: names only, nothing of the plan. Read by anyone who may see the member list
/// (not a Guest), so a person without billing rights is told who has them.
/// </summary>
public sealed record ListBillingManagersQuery(Guid WorkspaceId)
    : IQuery<Result<IReadOnlyList<BillingManagerDto>>>, IAuthenticatedRequest, IWorkspaceRequest, IReadRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewMembers;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
    ResourceRef? IRequirePermission.Resource => Resource;
}

public sealed class ListBillingManagersQueryHandler(
    BillingManagerReader managers, IActorLookupService actors, ICurrentRequestContext request)
    : IRequestHandler<ListBillingManagersQuery, Result<IReadOnlyList<BillingManagerDto>>>
{
    public async Task<Result<IReadOnlyList<BillingManagerDto>>> Handle(ListBillingManagersQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<BillingManagerDto>>.Success(
            await managers.NamedAsync(actors, request.RequireAccountId(), query.WorkspaceId, cancellationToken));
}
