namespace Notrelix.Application.Features.Integrations.Calendar.Commands.ConnectCalendar;

public class ConnectCalendarCommandValidator : AbstractValidator<ConnectCalendarCommand>
{
    public ConnectCalendarCommandValidator()
    {
        RuleFor(x => x.ConnectionId)
            .NotEmpty();

        RuleFor(x => x.ExternalCalendarId)
            .NotEmpty()
            .MaximumLength(512);

        RuleFor(x => x.SyncDirection)
            .NotEmpty()
            .Must(d => Enum.TryParse<CalendarSyncDirection>(d, ignoreCase: true, out _))
            .WithMessage("SyncDirection must be one of: Push, Pull, Both.");

        RuleFor(x => x.WorkspaceId)
            .NotEmpty();
    }
}
