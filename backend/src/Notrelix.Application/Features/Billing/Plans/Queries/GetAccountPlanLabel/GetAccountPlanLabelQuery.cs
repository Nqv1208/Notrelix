using Notrelix.Application.Common.Models;

namespace Notrelix.Application.Features.Billing.Plans.Queries.GetAccountPlanLabel;

/// <summary>The name of the plan an Account is on, for a label next to the Account. Nothing else of the plan is carried.</summary>
public sealed record AccountPlanLabelDto(string Code, string Name, string Tier);

/// <summary>
/// The plan label of the Account the request names. It is the plan the Billing resolution already gives
/// (<see cref="BillingPlanResolver"/>, the same read as the workspace plan page), never <c>Account.PlanCode</c>. Only an Account Owner or
/// Admin may read it (<see cref="PermissionAction.ManageAccount"/>): the label needs no Billing permission and exposes no price, limit or
/// subscription state. Everyone else is refused, so the client shows nothing.
/// </summary>
public sealed record GetAccountPlanLabelQuery
    : IQuery<Result<AccountPlanLabelDto>>, IAuthenticatedRequest, IAccountRequest, IReadRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAccount;
    public ResourceRef? Resource => null;
}

public sealed class GetAccountPlanLabelQueryHandler : IRequestHandler<GetAccountPlanLabelQuery, Result<AccountPlanLabelDto>>
{
    private readonly BillingPlanResolver _resolver;
    private readonly ICurrentRequestContext _requestContext;

    public GetAccountPlanLabelQueryHandler(BillingPlanResolver resolver, ICurrentRequestContext requestContext)
    {
        _resolver = resolver;
        _requestContext = requestContext;
    }

    public async Task<Result<AccountPlanLabelDto>> Handle(GetAccountPlanLabelQuery request, CancellationToken cancellationToken)
    {
        var plan = await _resolver.ResolveAsync(_requestContext.RequireAccountId(), cancellationToken);
        return Result<AccountPlanLabelDto>.Success(new AccountPlanLabelDto(plan.Code, plan.Name, plan.Tier.ToString()));
    }
}
