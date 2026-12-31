using Notrelix.Application.Common.Models;
using Notrelix.Domain.Billing.Usage;

namespace Notrelix.Application.Features.Billing.Usage.Queries.GetBillingUsage;

/// <summary>
/// The successful automation runs of the month, for the account and split over its workspaces. There is no limit on runs:
/// the number is shown only.
/// </summary>
public sealed record BillingUsageDto(
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd,
    long Runs,
    IReadOnlyList<WorkspaceUsage> Workspaces);

public record GetBillingUsageQuery(Guid WorkspaceId)
    : IQuery<Result<BillingUsageDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.usage"), WorkspaceId, WorkspaceId);
}

public sealed class GetBillingUsageQueryHandler(
    IBillingUsageStore usage, ICurrentRequestContext requestContext, IDateTimeProvider clock)
    : IRequestHandler<GetBillingUsageQuery, Result<BillingUsageDto>>
{
    public async Task<Result<BillingUsageDto>> Handle(GetBillingUsageQuery request, CancellationToken cancellationToken)
    {
        var period = UsagePeriod.MonthOf(clock.UtcNow);
        var rows = await usage.ReadAsync(
            requestContext.RequireAccountId(), request.WorkspaceId, UsageMetrics.AutomationRun, period.Start, cancellationToken);
        return Result<BillingUsageDto>.Success(
            new BillingUsageDto(period.Start, period.End, rows.Sum(row => row.Used), rows));
    }
}
