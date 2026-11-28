using Notrelix.API.Contracts.Collaboration.ReadStates;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Collaboration.ReadStates;
using Notrelix.Application.Features.Collaboration.ReadStates.Commands.MarkCommentsRead;
using Notrelix.Application.Features.Collaboration.ReadStates.Queries.GetCommentReadState;

namespace Notrelix.API.Endpoints.Collaboration.ReadStates;

/// <summary>
/// UC-COL-G14: where the caller stopped reading an item's or a page's comments, and how many came after
/// (Lead decision L17: a forward-only boundary, the unread count derived).
/// </summary>
public static class MapCommentReadStateEndpoints
{
    public static IEndpointRouteBuilder MapCommentReadStatesEndpoints(this IEndpointRouteBuilder app)
    {
        var items = app.MapGroup("/api/v1/board-items/{itemId:guid}/read-state")
            .WithTags("Collaboration.ReadStates")
            .WithOpenApi();
        items.MapResourceGet("/", (Guid itemId, ISender sender, CancellationToken ct) =>
                GetAsync(GetCommentReadStateQuery.ForBoardItem(itemId), sender, ct))
            .WithName("Collaboration.ReadStates.GetBoardItemReadState")
            .WithSummary("The caller's read boundary on an item's comments and the unread count")
            .Produces<CommentReadStateDto>(StatusCodes.Status200OK, "application/json");
        items.MapResourcePut("/", (Guid itemId, MarkCommentsReadRequest body, ISender sender, CancellationToken ct) =>
                MarkAsync(MarkCommentsReadCommand.ForBoardItem(itemId, body.UpToCommentId), sender, ct))
            .WithIdempotencyKey()
            .WithName("Collaboration.ReadStates.MarkBoardItemCommentsRead")
            .WithSummary("Mark an item's comments read up to one of them");

        var pages = app.MapGroup("/api/v1/pages/{pageId:guid}/read-state")
            .WithTags("Collaboration.ReadStates")
            .WithOpenApi();
        pages.MapResourceGet("/", (Guid pageId, ISender sender, CancellationToken ct) =>
                GetAsync(GetCommentReadStateQuery.ForPage(pageId), sender, ct))
            .WithName("Collaboration.ReadStates.GetPageReadState")
            .WithSummary("The caller's read boundary on a page's comments and the unread count")
            .Produces<CommentReadStateDto>(StatusCodes.Status200OK, "application/json");
        pages.MapResourcePut("/", (Guid pageId, MarkCommentsReadRequest body, ISender sender, CancellationToken ct) =>
                MarkAsync(MarkCommentsReadCommand.ForPage(pageId, body.UpToCommentId), sender, ct))
            .WithIdempotencyKey()
            .WithName("Collaboration.ReadStates.MarkPageCommentsRead")
            .WithSummary("Mark a page's comments read up to one of them");

        return app;
    }

    private static async Task<IResult> GetAsync(GetCommentReadStateQuery query, ISender sender, CancellationToken ct) =>
        (await sender.Send(query, ct)).ToApiResult();

    private static async Task<IResult> MarkAsync(MarkCommentsReadCommand command, ISender sender, CancellationToken ct) =>
        (await sender.Send(command, ct)).ToNoContentResult();
}
