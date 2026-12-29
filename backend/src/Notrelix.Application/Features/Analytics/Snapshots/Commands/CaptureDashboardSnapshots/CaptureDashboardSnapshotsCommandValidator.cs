namespace Notrelix.Application.Features.Analytics.Snapshots.Commands.CaptureDashboardSnapshots;

public sealed class CaptureDashboardSnapshotsCommandValidator : AbstractValidator<CaptureDashboardSnapshotsCommand>
{
    public CaptureDashboardSnapshotsCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.DashboardId).NotEmpty();
        RuleFor(x => x.SourceCutoff).NotEqual(default(DateTimeOffset));
    }
}
