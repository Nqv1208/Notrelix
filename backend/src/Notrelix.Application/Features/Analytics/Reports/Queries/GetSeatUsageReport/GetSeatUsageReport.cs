using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Analytics.Abstractions;
using Notrelix.Application.Features.Billing.Public.Facts;

namespace Notrelix.Application.Features.Analytics.Reports.Queries.GetSeatUsageReport;

/// <param name="Code">A Billing capability code: member seats, guest seats, storage in GB, automation rules or workspaces.</param>
/// <param name="Used">In use across the whole account now.</param>
/// <param name="Limit">The plan's limit; null when unlimited or when the plan does not include the capability.</param>
public sealed record UsageAgainstLimitDto(string Code, bool Included, int Used, int? Limit);

/// <param name="WeekStart">Monday 00:00 UTC of the week.</param>
public sealed record MembersAddedWeekDto(DateTimeOffset WeekStart, int Added);

/// <param name="Usage">Billing's figures, read now.</param>
/// <param name="MembersAdded">
/// The trend: people added to this Workspace per week, oldest first. It counts joins as Analytics recorded them; it is not a
/// history of seats in use (nobody who left is subtracted, and no such history is kept).
/// </param>
public sealed record SeatUsageReportDto(
    DateTimeOffset GeneratedAt, IReadOnlyList<UsageAgainstLimitDto> Usage, IReadOnlyList<MembersAddedWeekDto> MembersAdded);

/// <summary>
/// Seats and usage against the plan limits, with the weekly trend of members added. Needs <c>ViewBilling</c>, as the billing
/// reads do. Read only: it never charges, consumes or changes an entitlement.
/// </summary>
public sealed record GetSeatUsageReportQuery(Guid WorkspaceId, int Weeks = WorkReportPeriod.DefaultWeeks)
    : IQuery<Result<SeatUsageReportDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ViewBilling;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("billing.capability"), WorkspaceId, WorkspaceId);
}

public sealed class GetSeatUsageReportQueryValidator : AbstractValidator<GetSeatUsageReportQuery>
{
    public GetSeatUsageReportQueryValidator()
    {
        RuleFor(x => x.Weeks).InclusiveBetween(WorkReportPeriod.MinWeeks, WorkReportPeriod.MaxWeeks);
    }
}

public sealed class GetSeatUsageReportQueryHandler(
    IBillingCapabilityFacts billing, IUsageRollupReader rollup, ICurrentRequestContext request, IDateTimeProvider clock)
    : IRequestHandler<GetSeatUsageReportQuery, Result<SeatUsageReportDto>>
{
    private static readonly string[] Reported =
    [
        BillingCapabilityCode.MemberSeat, BillingCapabilityCode.GuestSeat, BillingCapabilityCode.StorageGb,
        BillingCapabilityCode.AutomationRule, BillingCapabilityCode.WorkspaceCount,
    ];

    public async Task<Result<SeatUsageReportDto>> Handle(GetSeatUsageReportQuery query, CancellationToken cancellationToken)
    {
        var accountId = request.RequireAccountId();
        var usage = new List<UsageAgainstLimitDto>(Reported.Length);
        foreach (var code in Reported)
        {
            // Zero units asked for: this reads the figures and admits nothing. A Billing that cannot answer throws.
            var fact = await billing.GetCapabilityAsync(accountId, query.WorkspaceId, code, 0, cancellationToken)
                ?? throw new BillingUnavailableException();
            var included = fact.IsAvailable || fact.Limit > 0;
            usage.Add(new UsageAgainstLimitDto(code, included, fact.Used ?? 0, included ? fact.Limit : null));
        }

        var now = clock.UtcNow;
        var weeks = WorkReportPeriod.WeekStarts(now, query.Weeks);
        var added = await rollup.MembersAddedAsync(query.WorkspaceId, DateOnly.FromDateTime(weeks[0].UtcDateTime), cancellationToken);

        return Result<SeatUsageReportDto>.Success(new SeatUsageReportDto(
            now,
            usage,
            weeks.Select(week =>
            {
                var first = DateOnly.FromDateTime(week.UtcDateTime);
                return new MembersAddedWeekDto(week, added.Where(d => d.Day >= first && d.Day < first.AddDays(7)).Sum(d => d.Added));
            }).ToList()));
    }
}
