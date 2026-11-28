namespace Notrelix.Application.Features.Collaboration.ReadStates;

/// <summary>The comment targets that keep read state (UC-COL-G14) ; each is read under its own view action (ViewPage, ViewBoard).</summary>
internal static class CommentReadTargets
{
    public const string BoardItemKind = "work-management.board-item";
    public const string PageKind = "documents.page";

    public static bool IsSupported(ResourceKind kind) => kind.Value is BoardItemKind or PageKind;
}

/// <summary>Where the person stopped reading a target's comments, and how many came after (derived, L17).</summary>
public sealed record CommentReadStateDto(Guid? LastReadCommentId, DateTimeOffset? LastReadAt, int UnreadCount);
