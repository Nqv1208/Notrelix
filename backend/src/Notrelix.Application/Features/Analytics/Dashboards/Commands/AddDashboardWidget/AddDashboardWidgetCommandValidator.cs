namespace Notrelix.Application.Features.Analytics.Dashboards.Commands.AddDashboardWidget;

public class AddDashboardWidgetCommandValidator : AbstractValidator<AddDashboardWidgetCommand>
{
    public AddDashboardWidgetCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.DashboardId).NotEmpty();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Config).NotEmpty();
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}
