namespace Notrelix.API.Contracts.Collaboration.Comments.Requests;

/// <param name="MentionedTeamIds">Teams of the Workspace to mention (UC-COL-B04): each current member who can open the source is told.</param>
public record CreateCommentRequest(string ContentMd, Guid? ParentCommentId = null, Guid[]? MentionedUserIds = null, CommentAnchorRequest? Anchor = null, Guid[]? MentionedTeamIds = null);

/// <summary>A quoted range inside one block of the commented page (page comments only; offsets are UTF-16 code units of the block's plain text).</summary>
public record CommentAnchorRequest(Guid BlockId, string Quote, int Start, int End);
