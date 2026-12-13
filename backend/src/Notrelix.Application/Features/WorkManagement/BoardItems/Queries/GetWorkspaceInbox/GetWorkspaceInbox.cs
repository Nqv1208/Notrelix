using System.Globalization;
using System.Text;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Chat.Public.SpaceViewFacts;
using Notrelix.Application.Features.Collaboration.Public.Notifications;
using Notrelix.Application.Features.Documents.Public.PageTitles;
using Notrelix.Application.Features.Governance.Public.Visibility;
using Notrelix.Application.Features.WorkManagement.Abstractions;

namespace Notrelix.Application.Features.WorkManagement.BoardItems.Queries.GetWorkspaceInbox;

/// <summary>
/// The caller's own notifications in a Workspace, newest first, one page at a time. A notification about an
/// Item on a Board the caller can no longer read is not shown (COL-023: a historical notification never keeps
/// access alive). Each request scans at most <see cref="ScanLimit"/> notifications after the cursor and answers
/// at most <see cref="Limit"/> readable ones; <c>NextCursor</c> continues the listing, null when it ended.
/// </summary>
public record GetWorkspaceInboxQuery(Guid WorkspaceId, bool UnreadOnly, string? Cursor, int? Limit, string? State = null)
    : IQuery<Result<WorkspaceInboxDto>>, IAuthenticatedRequest, IReadRequest, IWorkspaceRequest, IRequirePermission
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;
    public const int ScanLimit = 100;

    /// <summary>The <c>state</c> values a listing accepts: the default list, the done entries, the snoozed entries.</summary>
    public static readonly string[] States = ["inbox", "done", "snoozed"];

    PermissionAction IRequirePermission.Action => PermissionAction.ViewWorkspace;
    ResourceRef IRequirePermission.Resource => ResourceRef.Create(ResourceKind.Create("workspaces.workspace"), WorkspaceId);
}

public sealed record InboxPersonDto(Guid Id, string Name);

public sealed record InboxTargetDto(string Kind, Guid Id, Guid? BoardId, string? Key, string? Title);

/// <summary>The approval request an "approval requested" entry is about and where it stands (Pending, Approved, Rejected, Cancelled).</summary>
public sealed record InboxApprovalDto(Guid RequestId, string Status);

public sealed record InboxEntryDto(
    Guid Id,
    string Type,
    DateTimeOffset CreatedAt,
    bool Unread,
    InboxPersonDto? Actor,
    string? Excerpt,
    InboxTargetDto? Target,
    bool NeedsReply = false,
    bool Muted = false,
    DateTimeOffset? SnoozedUntil = null,
    InboxApprovalDto? Approval = null);

public sealed record WorkspaceInboxDto(IReadOnlyList<InboxEntryDto> Items, string? NextCursor);

public class GetWorkspaceInboxQueryHandler(
    IWorkManagementDbContext context,
    ICurrentRequestContext requestContext,
    IResourceVisibility visibility,
    INotificationInbox inbox,
    IActorLookupService actors,
    IPageTitleFacts pageTitles,
    IChatSpaceViewFacts chatSpaces) : IRequestHandler<GetWorkspaceInboxQuery, Result<WorkspaceInboxDto>>
{
    private const string BoardItemKind = "work-management.board-item";
    private const string PageKind = "documents.page";
    private const string BoardKind = "work-management.board";
    private const string ChatSpaceKind = "chat.space";
    private const string IntegrationConnectionKind = "integrations.connection";

    /// <summary>The notification type Collaboration stores for "someone asked you to approve an item".</summary>
    private const string ApprovalRequestedType = "approval.requested";

    public async Task<Result<WorkspaceInboxDto>> Handle(GetWorkspaceInboxQuery request, CancellationToken cancellationToken)
    {
        var userId = requestContext.UserId;
        var limit = Math.Clamp(request.Limit ?? GetWorkspaceInboxQuery.DefaultLimit, 1, GetWorkspaceInboxQuery.MaxLimit);
        if (!TryDecode(request.Cursor, out var beforeAt, out var beforeId))
        {
            return Result<WorkspaceInboxDto>.Failure("The cursor is not one this inbox issued.");
        }

        var view = request.State?.ToLowerInvariant() switch
        {
            "done" => InboxView.Done,
            "snoozed" => InboxView.Snoozed,
            _ => request.UnreadOnly ? InboxView.Unread : InboxView.Inbox
        };
        var scanned = await inbox.ListAsync(
            request.WorkspaceId, userId, view, beforeAt, beforeId,
            GetWorkspaceInboxQuery.ScanLimit, cancellationToken);
        if (scanned.Count == 0)
        {
            return Result<WorkspaceInboxDto>.Success(new WorkspaceInboxDto([], null));
        }

        var itemIds = scanned
            .Where(n => n.ResourceKind == BoardItemKind && n.ResourceId is not null)
            .Select(n => n.ResourceId!.Value)
            .Distinct()
            .ToList();
        var boardIds = scanned
            .Where(n => n.ResourceKind == BoardKind && n.ResourceId is not null)
            .Select(n => n.ResourceId!.Value)
            .Distinct()
            .ToList();
        var readable = new Dictionary<Guid, (Guid BoardId, string? Key, string Name)>();
        // A notification about a Board itself (a new response to one of its forms) names the Board when the caller
        // may still read it; otherwise it is not shown.
        var readableBoards = new Dictionary<Guid, string>();
        if (itemIds.Count > 0 || boardIds.Count > 0)
        {
            var visibleBoardIds = await visibility.VisibleBoardIdsAsync(request.WorkspaceId, userId, cancellationToken);
            var shownBoardIds = boardIds.Where(visibleBoardIds.Contains).ToList();
            if (shownBoardIds.Count > 0)
            {
                readableBoards = (await context.Boards
                        .AsNoTracking()
                        .Where(b => shownBoardIds.Contains(b.Id) && b.WorkspaceId == request.WorkspaceId && b.DeletedAt == null)
                        .Select(b => new { b.Id, b.Title })
                        .ToListAsync(cancellationToken))
                    .ToDictionary(b => b.Id, b => b.Title);
            }

            if (itemIds.Count > 0 && visibleBoardIds.Count > 0)
            {
                readable = (await context.BoardItems
                        .AsNoTracking()
                        .Where(i => itemIds.Contains(i.Id)
                                    && i.WorkspaceId == request.WorkspaceId
                                    && i.DeletedAt == null
                                    // An Item in an archived group is out of the inbox until the group comes back.
                                    && !context.BoardGroups.Any(g => g.Id == i.GroupId && g.IsArchived)
                                    && visibleBoardIds.Contains(i.BoardId))
                        .Select(i => new { i.Id, i.BoardId, i.ItemKey, i.Name })
                        .ToListAsync(cancellationToken))
                    .ToDictionary(i => i.Id, i => (i.BoardId, i.ItemKey, i.Name));
            }
        }

        // A mention on a Page names the Page when the caller may still read it.
        var pageIds = scanned
            .Where(n => n.ResourceKind == PageKind && n.ResourceId is not null)
            .Select(n => n.ResourceId!.Value)
            .Distinct()
            .ToList();
        var readablePages = new Dictionary<Guid, string>();
        if (pageIds.Count > 0)
        {
            var visiblePageIds = (await visibility.VisiblePageIdsAsync(request.WorkspaceId, userId, cancellationToken)).ToHashSet();
            var titles = await pageTitles.TitlesAsync(
                request.WorkspaceId, pageIds.Where(visiblePageIds.Contains).ToList(), cancellationToken);
            readablePages = titles.ToDictionary(t => t.Key, t => t.Value);
        }

        // A chat notification names its channel while the caller is still a member of the space; once they left it, it is not shown.
        var chatSpaceIds = scanned
            .Where(n => n.ResourceKind == ChatSpaceKind && n.ResourceId is not null)
            .Select(n => n.ResourceId!.Value)
            .Distinct()
            .ToList();
        var viewableSpaces = chatSpaceIds.Count == 0
            ? new Dictionary<Guid, string?>()
            : (await chatSpaces.ViewableSpacesAsync(request.WorkspaceId, userId, chatSpaceIds, cancellationToken))
                .ToDictionary(s => s.Key, s => s.Value);

        // A notification without a target, or about an Item or Page the caller reads, is shown; about one they do not read, not.
        var shown = scanned
            .Where(n => n.ResourceId is null
                        || (n.ResourceKind == BoardItemKind && readable.ContainsKey(n.ResourceId.Value))
                        || (n.ResourceKind == PageKind && readablePages.ContainsKey(n.ResourceId.Value))
                        || (n.ResourceKind == BoardKind && readableBoards.ContainsKey(n.ResourceId.Value))
                        || (n.ResourceKind == ChatSpaceKind && viewableSpaces.ContainsKey(n.ResourceId.Value))
                        || (n.ResourceKind != BoardItemKind && n.ResourceKind != PageKind && n.ResourceKind != BoardKind && n.ResourceKind != ChatSpaceKind))
            .ToList();
        var page = shown.Take(limit).ToList();

        var actorIds = page.Select(n => n.ActorUserId).OfType<Guid>().Distinct().ToList();
        var people = (await actors.FindManyAsync(actorIds, cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);

        // An "approval requested" entry carries the caller's own request on that Item and its state, so the
        // reading pane can decide it while it is pending.
        var approvalItemIds = page
            .Where(n => n.NotificationType == ApprovalRequestedType && n.ResourceId is not null)
            .Select(n => n.ResourceId!.Value)
            .Distinct()
            .ToList();
        var approvalByItem = new Dictionary<Guid, InboxApprovalDto>();
        if (approvalItemIds.Count > 0)
        {
            var itemKind = ResourceKind.Create(BoardItemKind);
            var requests = await context.ApprovalRequests
                .AsNoTracking()
                .Where(r => r.WorkspaceId == request.WorkspaceId
                            && r.DeletedAt == null
                            && r.Target.Kind == itemKind
                            && approvalItemIds.Contains(r.Target.ResourceId)
                            && r.Steps.Any(step => step.ApproverUserId == userId))
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new { r.Id, r.Status, ItemId = r.Target.ResourceId })
                .ToListAsync(cancellationToken);
            foreach (var r in requests)
            {
                approvalByItem.TryAdd(r.ItemId, new InboxApprovalDto(r.Id, r.Status.ToString()));
            }
        }

        var items = page.Select(n =>
        {
            InboxTargetDto? target = null;
            if (n.ResourceKind == BoardItemKind && n.ResourceId is { } itemId && readable.TryGetValue(itemId, out var item))
            {
                target = new InboxTargetDto("item", itemId, item.BoardId, item.Key, item.Name);
            }
            else if (n.ResourceKind == PageKind && n.ResourceId is { } pageId && readablePages.TryGetValue(pageId, out var pageTitle))
            {
                target = new InboxTargetDto("doc", pageId, null, null, pageTitle);
            }
            else if (n.ResourceKind == BoardKind && n.ResourceId is { } boardId && readableBoards.TryGetValue(boardId, out var boardName))
            {
                target = new InboxTargetDto("board", boardId, boardId, null, boardName);
            }

            else if (n.ResourceKind == ChatSpaceKind && n.ResourceId is { } spaceId && viewableSpaces.TryGetValue(spaceId, out var spaceName))
            {
                target = new InboxTargetDto("chat", spaceId, null, null, spaceName);
            }

            else if (n.ResourceKind == IntegrationConnectionKind && n.ResourceId is { } connectionId)
            {
                // A connection notice names the connection in its body; the Inbox links to the Integrations page.
                target = new InboxTargetDto("connection", connectionId, null, null, n.Body ?? string.Empty);
            }

            return new InboxEntryDto(
                n.NotificationId,
                n.NotificationType,
                n.CreatedAt,
                n.Unread,
                n.ActorUserId is { } actorId ? new InboxPersonDto(actorId, people.GetValueOrDefault(actorId, string.Empty)) : null,
                n.Body,
                target,
                n.NeedsReply,
                n.Muted,
                n.SnoozedUntil,
                n.NotificationType == ApprovalRequestedType
                    && n.ResourceId is { } approvalItemId
                    && approvalByItem.TryGetValue(approvalItemId, out var approval)
                        ? approval
                        : null);
        }).ToList();

        // More may follow when readable ones were left over, or when the scan was full.
        var last = shown.Count > limit ? page[^1] : scanned.Count == GetWorkspaceInboxQuery.ScanLimit ? scanned[^1] : null;
        return Result<WorkspaceInboxDto>.Success(new WorkspaceInboxDto(items, last is null ? null : Encode(last)));
    }

    private static string Encode(InboxNotification last) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(
            $"{last.CreatedAt.UtcTicks.ToString(CultureInfo.InvariantCulture)}|{last.NotificationId:N}"))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    private static bool TryDecode(string? cursor, out DateTimeOffset? at, out Guid? id)
    {
        at = null;
        id = null;
        if (string.IsNullOrEmpty(cursor)) return true;
        try
        {
            var padded = cursor.Replace('-', '+').Replace('_', '/');
            padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(padded)).Split('|');
            if (parts.Length != 2
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                || !Guid.TryParseExact(parts[1], "N", out var parsedId)
                || ticks > DateTimeOffset.MaxValue.UtcTicks)
            {
                return false;
            }

            at = new DateTimeOffset(ticks, TimeSpan.Zero);
            id = parsedId;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public class GetWorkspaceInboxQueryValidator : AbstractValidator<GetWorkspaceInboxQuery>
{
    public GetWorkspaceInboxQueryValidator()
    {
        RuleFor(x => x.WorkspaceId).NotEmpty();
        RuleFor(x => x.Limit).InclusiveBetween(1, GetWorkspaceInboxQuery.MaxLimit).When(x => x.Limit is not null);
        RuleFor(x => x.Cursor).MaximumLength(200);
        RuleFor(x => x.State)
            .Must(state => GetWorkspaceInboxQuery.States.Contains(state!, StringComparer.OrdinalIgnoreCase))
            .When(x => x.State is not null)
            .WithMessage("The state must be inbox, done or snoozed.");
    }
}
