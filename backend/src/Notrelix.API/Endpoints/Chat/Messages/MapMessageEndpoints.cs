using Notrelix.API.Contracts.Chat.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Chat.Messages.Commands.DeleteMessage;
using Notrelix.Application.Features.Chat.Messages.Commands.EditMessage;
using Notrelix.Application.Features.Chat.Messages.Commands.ModerateDeleteMessage;
using Notrelix.Application.Features.Chat.Messages.Commands.SendMessage;
using Notrelix.Application.Features.Chat.Messages.Queries.ListMessages;
using Notrelix.Application.Features.Chat.Messages.DTOs;

namespace Notrelix.API.Endpoints.Chat.Messages;

/// <summary>Messages of a space: send, read by cursor, edit and delete (UC-CHT-B01 to B05).</summary>
public static class MapMessageEndpoints
{
    public static IEndpointRouteBuilder MapMessageRoutes(this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/api/v1/workspaces/{workspaceId:guid}/chat")
            .WithTags("Chat.Messages")
            .WithOpenApi();

        group.MapWorkspaceGet("/spaces/{spaceId:guid}/messages", ListAsync)
            .WithName("Chat.Messages.List")
            .WithSummary("List a page of a space's messages")
            .WithDescription("Give at most one of before, after and around (sequence numbers). With none, the newest page. Ascending by sequence; tombstones are included. limit is 1 to 100, default 50. A space the caller cannot see is 404.")
            .Produces<MessagePageDto>(StatusCodes.Status200OK)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);

        group.MapWorkspacePost("/spaces/{spaceId:guid}/messages", SendAsync)
            .WithIdempotencyKey()
            .WithName("Chat.Messages.Send")
            .WithSummary("Send a message to a space")
            .WithDescription("clientMessageId is the sender's key for the message: stickerId (one of the Notrelix catalog) sends a sticker alone: no text, no voice, no mentions, and a sticker is never edited; an unknown id is 400. a retry with the same one returns the stored message with 200 and stores nothing. The first send returns 201. Idempotency-Key is the transport key and is required on this endpoint. An archived channel is 409 channel-archived; a space the caller is not a member of is 404. mentions are the structured mentions of the text (person, channel link, @channel, @here): each is checked against the channel on the server and the response lists the stored ones in mentions and the ones not stored in mentionNotices (cannot-view: stored, nobody is notified; unknown, link-not-visible, broadcast-not-allowed, no-audience: shown as text). A malformed mention is 400 (mention-invalid, mention-limit-exceeded). An @channel or @here in a channel of more than 50 members needs confirmBroadcast true, otherwise 409 broadcast-confirmation-required. A new message is counted per person and per space (chat.send) and an @channel or @here also under chat.broadcast, from which a Workspace Admin is not exempt; a repeat of a stored send costs nothing. Over a limit the answer is 429 with a Retry-After header, errorCode rate_limit.exceeded and ruleCode rate-limited; a channel in slow mode answers 429 with ruleCode slow-mode and the seconds to wait. The sender keeps the text and retries after the wait.")
            .Produces<SendMessageResultDto>(StatusCodes.Status200OK)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status429TooManyRequests);

        group.MapWorkspacePatch("/messages/{messageId:guid}", EditAsync)
            .WithName("Chat.Messages.Edit")
            .WithSummary("Edit the text of your own message")
            .WithDescription("Only the author edits. A stale expectedVersion is 412. A deleted message or a system message cannot be edited (409). The sequence never changes. When the text changes, mentions replaces the message's mentions (same rules as the send); the text unchanged changes nothing.")
            .Produces<MessageDto>(StatusCodes.Status200OK)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status412PreconditionFailed);

        group.MapWorkspaceDelete("/messages/{messageId:guid}", DeleteAsync)
            .WithName("Chat.Messages.Delete")
            .WithSummary("Delete your own message, leaving a tombstone")
            .WithDescription("The content is removed; the author, the time and the sequence stay. Pass expectedVersion as a query parameter; 412 when it is stale. Deleting an existing tombstone changes nothing.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status412PreconditionFailed);

        group.MapWorkspacePost("/messages/{messageId:guid}/moderation", ModerateAsync)
            .WithName("Chat.Messages.Moderate")
            .WithSummary("Remove another person's message as a moderator")
            .WithDescription("Needs the moderate action (a Workspace Owner or Admin by default). The reason (1 to 500 characters) goes to the Audit record with the moderator and the message; the message text does not. The message becomes a tombstone that shows it was removed by a moderator (removedByModerator). A stale expectedVersion is 412. A moderator does not read a private channel by role: it is 404. Removing your own message is 400 (use Delete), a system message or an archived channel is 409. A message that is already a tombstone returns 204 and changes nothing.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status412PreconditionFailed);

        return app;
    }

    private static async Task<IResult> ListAsync(
        Guid workspaceId,
        Guid spaceId,
        [FromQuery] long? before,
        [FromQuery] long? after,
        [FromQuery] long? around,
        [FromQuery] int? limit,
        ISender sender)
    {
        var result = await sender.Send(new ListMessagesQuery(
            workspaceId, spaceId, before, after, around, limit ?? ListMessagesQuery.DefaultLimit));
        return result.ToApiResult();
    }

    private static async Task<IResult> SendAsync(Guid workspaceId, Guid spaceId, SendMessageRequest body, ISender sender)
    {
        var result = await sender.Send(new SendMessageCommand(
            workspaceId, spaceId, body.Content ?? string.Empty, body.ClientMessageId ?? string.Empty, body.ReplyToId,
            body.Mentions?.Select(m => m.ToInput()).ToList(), body.ConfirmBroadcast ?? false, body.VoiceMessage ?? false, body.StickerId));
        if (!result.Succeeded)
            return result.ToApiResult();

        return result.Data!.Created
            ? Results.Json(result.Data.Message, statusCode: StatusCodes.Status201Created)
            : Results.Ok(result.Data.Message);
    }

    private static async Task<IResult> EditAsync(Guid workspaceId, Guid messageId, EditMessageRequest body, ISender sender)
    {
        if (body.ExpectedVersion is not { } expectedVersion)
            return EndpointExtensions.InvalidInput("expectedVersion is required.");

        var result = await sender.Send(new EditMessageCommand(
            workspaceId, messageId, body.Content ?? string.Empty, expectedVersion, body.Mentions?.Select(m => m.ToInput()).ToList(), body.ConfirmBroadcast ?? false));
        return result.ToApiResult();
    }

    private static async Task<IResult> DeleteAsync(Guid workspaceId, Guid messageId, [FromQuery] long? expectedVersion, ISender sender)
    {
        if (expectedVersion is not { } version)
            return EndpointExtensions.InvalidInput("expectedVersion is required as a query parameter.");

        var result = await sender.Send(new DeleteMessageCommand(workspaceId, messageId, version));
        return result.ToNoContentResult();
    }

    private static async Task<IResult> ModerateAsync(Guid workspaceId, Guid messageId, ModerateMessageRequest body, ISender sender)
    {
        if (body.ExpectedVersion is not { } version)
            return EndpointExtensions.InvalidInput("expectedVersion is required.");
        if (string.IsNullOrWhiteSpace(body.Reason))
            return EndpointExtensions.InvalidInput("reason is required.");

        var result = await sender.Send(new ModerateDeleteMessageCommand(workspaceId, messageId, body.Reason, version));
        return result.ToNoContentResult();
    }
}
