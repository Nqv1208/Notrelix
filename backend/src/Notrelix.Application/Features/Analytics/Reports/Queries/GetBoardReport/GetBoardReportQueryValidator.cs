namespace Notrelix.Application.Features.Analytics.Reports.Queries.GetBoardReport;

public class GetBoardReportQueryValidator : AbstractValidator<GetBoardReportQuery>
{
    public GetBoardReportQueryValidator()
    {
        RuleFor(x => x.Weeks)
            .InclusiveBetween(WorkReportPeriod.MinWeeks, WorkReportPeriod.MaxWeeks);
        RuleFor(x => x.AssigneeId)
            .NotEqual(Guid.Empty)
            .When(x => x.AssigneeId is not null);
    }
}
