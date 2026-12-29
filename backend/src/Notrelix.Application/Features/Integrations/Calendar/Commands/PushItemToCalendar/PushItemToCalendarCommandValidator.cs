namespace Notrelix.Application.Features.Integrations.Calendar.Commands.PushItemToCalendar;

public sealed class PushItemToCalendarCommandValidator : AbstractValidator<PushItemToCalendarCommand>
{
    public PushItemToCalendarCommandValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.ItemId).NotEmpty();
        RuleFor(x => x.IntegrationId).NotEmpty();
    }
}
