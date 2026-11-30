using Notrelix.API.Contracts.Collaboration.Comments.Requests;
using Notrelix.API.Extensions;
using Notrelix.Application.Features.Collaboration.Comments.DTOs;
using Notrelix.Application.Features.Collaboration.Comments.Commands.CreateComment;

namespace Notrelix.API.Endpoints.Collaboration.Comments.Commands;

public static class CreateCommentEndpoint
{
    public static IEndpointRouteBuilder MapCreateBoardItemComment(this IEndpointRouteBuilder group)
    {
        group.MapResourcePost("/", CreateBoardItemCommentAsync)
            .WithIdempotencyKey()
            .WithName("Collaboration.Comments.CreateBoardItemComment")
            .WithTags("Collaboration.Comments")
            .WithSummary("Create a comment on a board item");
        return group;
    }

    public static IEndpointRouteBuilder MapCreatePageComment(this IEndpointRouteBuilder group)
    {
        group.MapResourcePost("/", CreatePageCommentAsync)
            .WithIdempotencyKey()
            .WithName("Collaboration.Comments.CreatePageComment")
            .WithTags("Collaboration.Comments")
            .WithSummary("Create a comment on a page");
        return group;
    }

    private static async Task<IResult> CreateBoardItemCommentAsync(Guid boardItemId, CreateCommentRequest body, ISender sender)
    {
        var result = await sender.Send(CreateCommentCommand.ForBoardItem(boardItemId, body.ContentMd, body.ParentCommentId, body.MentionedUserIds, AnchorOf(body), body.MentionedTeamIds));
        return result.ToCreatedResult();
    }

    private static async Task<IResult> CreatePageCommentAsync(Guid pageId, CreateCommentRequest body, ISender sender)
    {
        var result = await sender.Send(CreateCommentCommand.ForPage(pageId, body.ContentMd, body.ParentCommentId, body.MentionedUserIds, AnchorOf(body), body.MentionedTeamIds));
        return result.ToCreatedResult();
    }

    private static CommentAnchorInput? AnchorOf(CreateCommentRequest body) =>
        body.Anchor is null ? null : new CommentAnchorInput(body.Anchor.BlockId, body.Anchor.Quote, body.Anchor.Start, body.Anchor.End);
}
