using Notrelix.Domain.Analytics.Dashboards;

namespace Notrelix.Application.Features.Analytics.Dashboards.Commands.ChangeDashboardVisibility;

public class ChangeDashboardVisibilityCommandValidator : AbstractValidator<ChangeDashboardVisibilityCommand>
{
    public ChangeDashboardVisibilityCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.DashboardId).NotEmpty();
        RuleFor(x => x.Visibility).IsInEnum().NotEqual(DashboardVisibility.Public);
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}
