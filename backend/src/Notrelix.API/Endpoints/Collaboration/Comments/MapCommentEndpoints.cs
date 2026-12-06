using Notrelix.API.Endpoints.Collaboration.Comments.Commands;
using Notrelix.API.Endpoints.Collaboration.Comments.Queries;

namespace Notrelix.API.Endpoints.Collaboration.Comments;

public static class MapCommentEndpoints
{
    public static IEndpointRouteBuilder MapCommentsEndpoints(this IEndpointRouteBuilder app)
    {
        var boardItemGroup = app
            .MapGroup("/api/v1/board-items/{boardItemId:guid}/comments")
            .WithTags("Collaboration.Comments")
            .WithOpenApi();

        boardItemGroup.MapGetBoardItemComments();
        boardItemGroup.MapGetBoardItemCommentsPage();
        boardItemGroup.MapCreateBoardItemComment();
        boardItemGroup.MapBoardItemCommentReactions();

        var pageGroup = app
            .MapGroup("/api/v1/pages/{pageId:guid}/comments")
            .WithTags("Collaboration.Comments")
            .WithOpenApi();

        pageGroup.MapGetPageComments();
        pageGroup.MapGetPageCommentsPage();
        pageGroup.MapCreatePageComment();
        pageGroup.MapPageCommentReactions();

        var group = app
            .MapGroup("/api/v1/comments")
            .WithTags("Collaboration.Comments")
            .WithOpenApi();

        group.MapUpdateComment();
        group.MapDeleteComment();
        group.MapRestoreComment();
        group.MapResolveComment();
        group.MapReopenComment();

        return app;
    }
}
