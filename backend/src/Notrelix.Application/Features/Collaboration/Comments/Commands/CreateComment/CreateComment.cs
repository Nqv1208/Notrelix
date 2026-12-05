using global::Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.Comments.DTOs;
using Notrelix.Application.Features.Collaboration.Comments.Services;
using Notrelix.Application.Features.Collaboration.Notifications;
using Notrelix.Application.Features.Documents.Public.PageBlocks;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.Public.ItemNotifications;
using Notrelix.Application.Features.Collaboration.RateLimits;
using Notrelix.Application.Features.Workspaces.Public.Teams;

namespace Notrelix.Application.Features.Collaboration.Comments.Commands.CreateComment;

[IdempotencyOperation("collaboration.comments.create-comment.v1")]
public record CreateCommentCommand(ResourceKind ResourceKind, Guid ResourceId, string ContentMd, Guid? ParentCommentId, IReadOnlyList<Guid>? MentionedUserIds = null, CommentAnchorInput? Anchor = null, IReadOnlyList<Guid>? MentionedTeamIds = null) : ICommand<Result<Guid>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IIdempotentRequest
{
    public static CreateCommentCommand ForBoardItem(Guid boardItemId, string contentMd, Guid? parentCommentId, IReadOnlyList<Guid>? mentionedUserIds = null, CommentAnchorInput? anchor = null, IReadOnlyList<Guid>? mentionedTeamIds = null)
        => new(ResourceKind.Create(BoardItemKind), boardItemId, contentMd, parentCommentId, mentionedUserIds, anchor, mentionedTeamIds);

    public static CreateCommentCommand ForPage(Guid pageId, string contentMd, Guid? parentCommentId, IReadOnlyList<Guid>? mentionedUserIds = null, CommentAnchorInput? anchor = null, IReadOnlyList<Guid>? mentionedTeamIds = null)
        => new(ResourceKind.Create(PageKind), pageId, contentMd, parentCommentId, mentionedUserIds, anchor, mentionedTeamIds);

    private const string BoardItemKind = "work-management.board-item";
    private const string PageKind = "documents.page";

    public bool IsPageComment => ResourceKind.Value == PageKind;

    public PermissionAction Action => PermissionAction.CreateComment;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind, ResourceId);
}

public class CreateCommentCommandHandler : IRequestHandler<CreateCommentCommand, Result<Guid>>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IPageBlockFacts _pageBlocks;
    private readonly IWorkItemNotificationFacts _itemFacts;
    private readonly IResourceVisibility _visibility;
    private readonly IBoardRealtimeNotifier? _realtime;
    private readonly ICollaborationRateLimiter? _rateLimits;
    private readonly ITeamMembershipFacts? _teams;
    private readonly ICollaborationTargetAvailability? _availability;

    public CreateCommentCommandHandler(
        ICollaborationDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider,
        IPageBlockFacts pageBlocks,
        IWorkItemNotificationFacts itemFacts,
        IResourceVisibility visibility,
        IBoardRealtimeNotifier? realtime = null,
        ICollaborationRateLimiter? rateLimits = null,
        ITeamMembershipFacts? teams = null,
        ICollaborationTargetAvailability? availability = null)
    {
        _availability = availability;
        _realtime = realtime;
        _rateLimits = rateLimits;
        _teams = teams;
        _itemFacts = itemFacts;
        _visibility = visibility;
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _pageBlocks = pageBlocks;
    }

    public async Task<Result<Guid>> Handle(CreateCommentCommand request, CancellationToken ct)
    {
        // 30 comments a minute for one person in one Workspace (UC-COL-H05); a keyed replay never reaches here.
        if (_rateLimits is not null)
            await _rateLimits.RequireAsync(CollaborationRateLimitPolicy.Comment, _requestContext.RequireWorkspaceId(), _requestContext.UserId, ct);
        // No comment is written on a target that is in the trash (UC-COL-F01).
        if (_availability is not null) await _availability.RequireAsync(request.Resource, true, ct);
        var response = await HandleCore(request, ct);
        if (_realtime is not null) await _realtime.NotifyAsync(request, response, ct);
        return response;
    }

    private async Task<Result<Guid>> HandleCore(CreateCommentCommand request, CancellationToken ct)
    {
        var workspaceId = _requestContext.RequireWorkspaceId();

        var target = ResourceRef.Create(request.ResourceKind, request.ResourceId, workspaceId);
        var now = _dateTimeProvider.UtcNow;
        var accountId = _requestContext.RequireAccountId();
        var userId = _requestContext.UserId;

        var anchor = await ResolveAnchorAsync(request, workspaceId, ct);
        var mentioned = await MentionedPeopleAsync(request, workspaceId, userId, ct);

        Comment comment;
        if (request.ParentCommentId is null)
        {
            comment = Comment.Create(accountId, workspaceId, target, request.ContentMd, userId, now, anchor);
        }
        else
        {
            var parentComment = await FindLiveCommentAsync(request.ParentCommentId.Value, ct);

            // Replies are one level deep: replying to a reply joins the thread of its top-level comment.
            if (parentComment.ParentId is { } topLevelId)
            {
                parentComment = await FindLiveCommentAsync(topLevelId, ct);
            }

            var parentContext = ParentCommentContext.Create(parentComment.AccountId, parentComment.WorkspaceId, parentComment.Id, parentComment.Target, parentComment.IsDeleted);
            comment = Comment.CreateReply(accountId, workspaceId, target, request.ContentMd, userId, now, parentContext);
        }

        _context.Comments.Add(comment);

        var excerpt = NotificationExcerpt.From(request.ContentMd);
        var boardId = await ResolveMentionBoardAsync(request, workspaceId, ct);
        foreach (var mentionedUserId in mentioned)
        {
            // A mention of someone who cannot view the target (the Item's Board, or the Page) stays in the comment
            // text but creates no Mention, so no Inbox notification reaches a person who could not open it.
            if (request.IsPageComment)
            {
                if (!await CanViewPageAsync(workspaceId, mentionedUserId, request.ResourceId, ct))
                {
                    continue;
                }
            }
            else if (boardId is { } board && !await CanViewBoardAsync(workspaceId, mentionedUserId, board, ct))
            {
                continue;
            }

            var mention = Mention.Create(
                accountId,
                workspaceId,
                target,
                MentionType.User,
                mentionedUserId,
                userId,
                now,
                excerpt);
            _context.PageMentions.Add(mention);
        }

        return Result<Guid>.Success(comment.Id);
    }

    // DeletedAt is the mapped soft-delete column on Comment (IsDeleted is a Domain-only flag ignored in EF mapping).
    private async Task<Comment> FindLiveCommentAsync(Guid id, CancellationToken ct) =>
        await _context.Comments.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.DeletedAt == null, ct)
        ?? throw new NotFoundException(nameof(Comment), id);

    /// <summary>
    /// For an Item comment, the Board that decides who may be notified (Work Management fact). An Item that no
    /// longer exists yields <see cref="Guid.Empty"/>, which no one can view, so nobody is notified (fail closed).
    /// Page comments have no Board; their mentions are decided by the Page's visibility instead.
    /// </summary>
    private async Task<Guid?> ResolveMentionBoardAsync(CreateCommentCommand request, Guid workspaceId, CancellationToken ct)
    {
        if (request.IsPageComment || (request.MentionedUserIds is not { Count: > 0 } && request.MentionedTeamIds is not { Count: > 0 }))
        {
            return null;
        }

        var facts = await _itemFacts.FindAsync(workspaceId, request.ResourceId, null, ct);
        return facts?.BoardId ?? Guid.Empty;
    }

    /// <summary>
    /// The people a comment mentions: the named people, then the current members of each named Team (UC-COL-B04),
    /// once each. A Team is expanded here, into one mention per member, so the delivery check of COL-030 runs for
    /// every person exactly as for a named one; the author is never among a Team's mentions. A Team that is not an
    /// active Team of this Workspace refuses the comment.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> MentionedPeopleAsync(CreateCommentCommand request, Guid workspaceId, Guid authorId, CancellationToken ct)
    {
        var people = DistinctMentionedUsers(request.MentionedUserIds).ToList();
        var teamIds = (request.MentionedTeamIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (teamIds.Count == 0) return people;

        if (_teams is null) throw new InvalidOperationException("Team mentions need the Workspaces team facts.");
        var active = await _teams.ActiveTeamIdsAsync(workspaceId, teamIds, ct);
        var unknown = teamIds.Where(id => !active.Contains(id)).ToList();
        if (unknown.Count > 0)
        {
            throw new Notrelix.Application.Common.Exceptions.ValidationException([new ValidationFailure(
                nameof(CreateCommentCommand.MentionedTeamIds), "A mentioned team is not a team of this workspace.")]);
        }

        var seen = people.ToHashSet();
        foreach (var teamId in teamIds)
        {
            foreach (var memberId in await _teams.CurrentMemberIdsAsync(workspaceId, teamId, ct))
            {
                if (memberId != authorId && seen.Add(memberId)) people.Add(memberId);
            }
        }

        return people;
    }

    private async Task<bool> CanViewBoardAsync(Guid workspaceId, Guid userId, Guid boardId, CancellationToken ct)
    {
        var visible = await _visibility.VisibleBoardIdsAsync(workspaceId, userId, ct);
        return visible.Contains(boardId);
    }

    private async Task<bool> CanViewPageAsync(Guid workspaceId, Guid userId, Guid pageId, CancellationToken ct)
    {
        var visible = await _visibility.VisiblePageIdsAsync(workspaceId, userId, ct);
        return visible.Contains(pageId);
    }

    /// <summary>
    /// A text anchor belongs to a top-level comment on a page and names a live block of that page. The page itself
    /// was authorized by the pipeline; the block is a Documents fact, asked through its published port.
    /// </summary>
    private async Task<CommentAnchor?> ResolveAnchorAsync(CreateCommentCommand request, Guid workspaceId, CancellationToken ct)
    {
        if (request.Anchor is null)
        {
            return null;
        }

        if (!request.IsPageComment)
        {
            throw AnchorRejected("Only a comment on a page can be anchored to text.");
        }

        if (request.ParentCommentId is not null)
        {
            throw AnchorRejected("A reply is not anchored; it follows its thread.");
        }

        var anchor = CommentAnchor.ForTextRange(request.Anchor.BlockId, request.Anchor.Quote, request.Anchor.Start, request.Anchor.End);

        if (!await _pageBlocks.BlockBelongsToPageAsync(workspaceId, request.ResourceId, anchor.BlockId!.Value, ct))
        {
            throw AnchorRejected("The anchored block does not belong to the page.");
        }

        return anchor;
    }

    private static Notrelix.Domain.Common.Exceptions.BusinessRuleException AnchorRejected(string message) =>
        new(Notrelix.Domain.Collaboration.CollaborationRuleCodes.Collaboration_Comment_AnchorInvalid, message);

    private static IEnumerable<Guid> DistinctMentionedUsers(IReadOnlyList<Guid>? mentionedUserIds)
    {
        if (mentionedUserIds is null || mentionedUserIds.Count == 0)
        {
            return [];
        }

        return mentionedUserIds
            .Where(id => id != Guid.Empty)
            .Distinct();
    }
}
