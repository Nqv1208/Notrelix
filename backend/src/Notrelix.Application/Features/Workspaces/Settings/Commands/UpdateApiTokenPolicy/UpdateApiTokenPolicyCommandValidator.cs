using Notrelix.Domain.Workspaces.Workspaces;

namespace Notrelix.Application.Features.Workspaces.Settings.Commands.UpdateApiTokenPolicy;

public class UpdateApiTokenPolicyCommandValidator : AbstractValidator<UpdateApiTokenPolicyCommand>
{
    public UpdateApiTokenPolicyCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.MaxLifetimeDays)
            .Must(days => days is null || days.Value is >= 1 and <= WorkspaceSettings.ApiTokenMaxLifetimeDaysCeiling)
            .WithMessage($"API token maximum lifetime must be between 1 and {WorkspaceSettings.ApiTokenMaxLifetimeDaysCeiling} days, or none.");
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}
