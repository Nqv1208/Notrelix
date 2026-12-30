namespace Notrelix.Application.Features.Analytics.Dashboards.Queries.ExportDashboard;

public sealed class ExportDashboardQueryValidator : AbstractValidator<ExportDashboardQuery>
{
    public ExportDashboardQueryValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.DashboardId).NotEmpty();
        RuleFor(x => x.Format).Equal(ExportDashboardQuery.Csv).WithMessage("Only the csv format is available.");
    }
}
