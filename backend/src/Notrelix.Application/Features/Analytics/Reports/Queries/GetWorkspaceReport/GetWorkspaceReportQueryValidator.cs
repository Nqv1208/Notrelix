namespace Notrelix.Application.Features.Analytics.Reports.Queries.GetWorkspaceReport;

public class GetWorkspaceReportQueryValidator : AbstractValidator<GetWorkspaceReportQuery>
{
    public GetWorkspaceReportQueryValidator()
    {
        RuleFor(x => x.Weeks)
            .InclusiveBetween(WorkReportPeriod.MinWeeks, WorkReportPeriod.MaxWeeks);
        RuleFor(x => x.AssigneeId)
            .NotEqual(Guid.Empty)
            .When(x => x.AssigneeId is not null);
    }
}
