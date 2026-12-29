using Notrelix.Application.Features.Billing.Abstractions;

namespace Notrelix.Application.Features.Billing.Operator;

public sealed record OperatorSalesRequestDto(
    Guid Id, Guid AccountId, Guid WorkspaceId, Guid RequestedBy, string PlanFamily, DateTimeOffset RequestedAt);

/// <summary>
/// The contact-sales requests tenants stored, newest first. The operator only reads them: a request is written through a
/// bounded function on a tenant session and is never edited. The list is capped; the newest requests are the ones to answer.
/// </summary>
public sealed class OperatorSalesRequestService(IBillingDbContext context)
{
    public const int PageSize = 200;

    public async Task<IReadOnlyList<OperatorSalesRequestDto>> ListAsync(CancellationToken cancellationToken) =>
        await context.SalesRequests.AsNoTracking()
            .OrderByDescending(r => r.RequestedAt)
            .Take(PageSize)
            .Select(r => new OperatorSalesRequestDto(r.Id, r.AccountId, r.OriginWorkspaceId, r.RequestedBy, r.PlanFamily, r.RequestedAt))
            .ToListAsync(cancellationToken);
}
