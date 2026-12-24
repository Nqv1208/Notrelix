using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Automation.Public.RunOutcomes;

namespace Notrelix.Application.Features.Analytics.Reports.Queries.GetAutomationRunReport;

public sealed record AutomationFailureCategoryDto(string Category, int Runs);

/// <summary>
/// Runs, outcomes and failure categories of a Workspace's automation over the last N weeks (Monday 00:00 UTC to now).
/// <see cref="FailureRatePercent"/> is failed against succeeded plus failed, rounded to a whole percent; it is null when no run finished
/// (a cancelled run is shown but is neither a success nor a failure). No payload, error text or secret is carried.
/// </summary>
public sealed record AutomationRunReportDto(
    DateTimeOffset GeneratedAt,
    DateTimeOffset Since,
    int Weeks,
    Guid? RuleId,
    int Runs,
    int Succeeded,
    int Failed,
    int Cancelled,
    int? FailureRatePercent,
    IReadOnlyList<AutomationFailureCategoryDto> FailuresByCategory);

/// <summary>
/// The automation run outcome report. Until Governance defines a report permission it needs <c>ManageAutomation</c> (Owner and
/// Admin), the permission that already opens the automation rules and their runs; anyone else is refused as for those.
/// </summary>
public sealed record GetAutomationRunReportQuery(Guid WorkspaceId, int Weeks = WorkReportPeriod.DefaultWeeks, Guid? RuleId = null)
    : IQuery<Result<AutomationRunReportDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public PermissionAction Action => PermissionAction.ManageAutomation;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId, WorkspaceId);
}

public sealed class GetAutomationRunReportQueryValidator : AbstractValidator<GetAutomationRunReportQuery>
{
    public GetAutomationRunReportQueryValidator()
    {
        RuleFor(x => x.Weeks).Must(WorkReportPeriod.IsValid).WithMessage($"Weeks is {WorkReportPeriod.MinWeeks} to {WorkReportPeriod.MaxWeeks}.");
    }
}

public sealed class GetAutomationRunReportQueryHandler : IRequestHandler<GetAutomationRunReportQuery, Result<AutomationRunReportDto>>
{
    private readonly IAutomationRunFacts _facts;
    private readonly IDateTimeProvider _clock;

    public GetAutomationRunReportQueryHandler(IAutomationRunFacts facts, IDateTimeProvider clock)
    {
        _facts = facts;
        _clock = clock;
    }

    public async Task<Result<AutomationRunReportDto>> Handle(GetAutomationRunReportQuery request, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var since = WindowStart(now, request.Weeks);
        var fact = await _facts.OutcomesAsync(request.WorkspaceId, since, request.RuleId, cancellationToken);

        var decided = fact.Succeeded + fact.Failed;
        int? rate = decided == 0 ? null : (int)Math.Round(100.0 * fact.Failed / decided, MidpointRounding.AwayFromZero);
        return Result<AutomationRunReportDto>.Success(new AutomationRunReportDto(
            now, since, request.Weeks, request.RuleId,
            fact.Succeeded + fact.Failed + fact.Cancelled, fact.Succeeded, fact.Failed, fact.Cancelled, rate,
            fact.FailuresByClass.Select(c => new AutomationFailureCategoryDto(c.Category, c.Runs)).ToList()));
    }

    /// <summary>Monday 00:00 UTC of the first of the last <paramref name="weeks"/> weeks, the same week rule as the work report.</summary>
    internal static DateTimeOffset WindowStart(DateTimeOffset now, int weeks)
    {
        var day = now.UtcDateTime.Date;
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        return new DateTimeOffset(monday.AddDays(-7 * (weeks - 1)), TimeSpan.Zero);
    }
}
