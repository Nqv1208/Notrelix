using Notrelix.API.Extensions;
using Notrelix.Application.Features.Collaboration.Comments.Commands.RestoreComment;

namespace Notrelix.API.Endpoints.Collaboration.Comments.Commands;

public static class RestoreCommentEndpoint
{
    public static IEndpointRouteBuilder MapRestoreComment(this IEndpointRouteBuilder group)
    {
        group.MapResourcePost("/{commentId:guid}/restore", HandleAsync)
            .WithName("Collaboration.Comments.Restore")
            .WithTags("Collaboration.Comments")
            .WithSummary("Bring a deleted comment back")
            .WithDescription("The author may undo their own delete for ten minutes; a moderator of the target (workspace Owner or Admin, or the Manager of the board or page) may bring back any comment. A comment that is live, purged or unknown answers 404.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblems(StatusCodes.Status403Forbidden, StatusCodes.Status404NotFound);
        return group;
    }

    private static async Task<IResult> HandleAsync(Guid commentId, ISender sender)
    {
        var result = await sender.Send(new RestoreCommentCommand(commentId));
        return result.ToNoContentResult();
    }
}
