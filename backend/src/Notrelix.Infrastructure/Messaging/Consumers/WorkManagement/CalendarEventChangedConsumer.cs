using Notrelix.Application.Events.Integrations;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;

namespace Notrelix.Infrastructure.Messaging.Consumers.WorkManagement;

/// <summary>
/// UC-INT-H03 — Work Management applies the product-neutral calendar fact to the item it names. Integrations publishes the fact and
/// never writes Work Management data; this consumer owns the effect, through <see cref="ApplyCalendarChangeUseCase"/> and under the
/// workspace tenant the Platform runtime restored from the message. Only a "changed" fact for a board item is applied; a provider
/// "deleted" fact changes nothing here (the item stays, UC-INT-H07), and a fact for any other kind is not Work Management's.
/// The fact names the person who connected the calendar, who the change is attributed to.
/// </summary>
[OrderingNotApplicable("Each fact carries the whole title and date the provider held when it was read, and the endpoint runs one message at a time in the order the outbox hands them over, so the last fact applied is the newest one.")]
public sealed class CalendarEventChangedConsumer(
    ApplyCalendarChangeUseCase useCase,
    ILogger<CalendarEventChangedConsumer> logger) : IConsumer<CalendarEventChangedV1>
{
    public const string BoardItemKind = "work-management.board-item";

    public async Task Consume(ConsumeContext<CalendarEventChangedV1> context)
    {
        var message = context.Message;
        if (message.Change != "changed" || message.ItemKind != BoardItemKind) return;

        if (message.ActorUserId is not { } actor)
        {
            logger.LogWarning("Calendar fact {EventId} names nobody to attribute the change to; not applied", message.EventId);
            return;
        }

        var outcome = await useCase.ApplyAsync(
            message.WorkspaceIdValue, message.ItemId, message.Title, message.DueDate, actor, context.CancellationToken);
        logger.LogDebug("Calendar fact {EventId} for item {ItemId}: {Outcome}", message.EventId, message.ItemId, outcome);
    }
}
