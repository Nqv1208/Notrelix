using Notrelix.Application.Events.Collaboration;
using Notrelix.Application.Events.WorkManagement;
using Notrelix.Application.Features.WorkManagement.Public.ItemNotifications;
using Notrelix.Domain.Collaboration.Preferences;

namespace Notrelix.Infrastructure.Messaging.Consumers.Collaboration;

[OrderingNotApplicable("Following is a set: adding a person who already follows is a no-op, so deliveries commute.")]
public sealed class BoardItemCreatedFollowConsumer : IConsumer<BoardItemCreatedIntegrationEventV2>
{
    private readonly ItemFollowerNotifier _notifier;

    public BoardItemCreatedFollowConsumer(ItemFollowerNotifier notifier) => _notifier = notifier;

    public async Task Consume(ConsumeContext<BoardItemCreatedIntegrationEventV2> context)
    {
        var msg = context.Message;
        if (msg.AccountId is not { } accountId || accountId == Guid.Empty
            || msg.WorkspaceId is not { } workspaceId || msg.ActorUserId is not { } creator)
            return;

        await _notifier.EnsureFollowingAsync(
            accountId, workspaceId, msg.ItemId, creator, creator, DateTimeOffset.UtcNow, context.CancellationToken);
    }
}

[OrderingNotApplicable("Following is a set and each notification is keyed by the assignment event and person; deliveries commute.")]
public sealed class BoardItemMemberAssignedFollowConsumer : IConsumer<BoardItemMemberAssignedIntegrationEvent>
{
    private readonly ItemFollowerNotifier _notifier;
    private readonly IWorkItemNotificationFacts _work;

    public BoardItemMemberAssignedFollowConsumer(ItemFollowerNotifier notifier, IWorkItemNotificationFacts work)
    {
        _notifier = notifier;
        _work = work;
    }

    public async Task Consume(ConsumeContext<BoardItemMemberAssignedIntegrationEvent> context)
    {
        var msg = context.Message;
        var ct = context.CancellationToken;
        var now = DateTimeOffset.UtcNow;

        await _notifier.EnsureFollowingAsync(
            msg.AccountIdValue, msg.WorkspaceIdValue, msg.ItemId, msg.AssignedUserId, msg.AssignedBy, now, ct);

        var facts = await _work.FindAsync(msg.WorkspaceIdValue, msg.ItemId, null, ct);
        if (facts is null) return;

        // The assignee is told they were given the Item, unless they gave it to themselves.
        if (msg.AssignedUserId != msg.AssignedBy)
        {
            await _notifier.NotifyAsync(
                msg.AccountIdValue, msg.WorkspaceIdValue, msg.ItemId, msg.AssignedBy, msg.EventId,
                NotificationTypes.ItemAssignedProducedType, "You were assigned an item", null,
                [msg.AssignedUserId], now, ct);
        }

        // The other followers are told someone was added.
        await _notifier.NotifyFollowersAsync(
            msg.AccountIdValue, msg.WorkspaceIdValue, msg.ItemId, msg.AssignedBy, msg.EventId,
            NotificationTypes.ItemAssigneeAddedProducedType, "An item you follow has a new assignee", null,
            [msg.AssignedUserId], now, ct);
    }
}

[OrderingNotApplicable("Each status change notifies independently, keyed by the change event and person; notifications never supersede each other.")]
public sealed class BoardItemStatusChangedFollowConsumer : IConsumer<BoardItemFieldValueChangedIntegrationEvent>
{
    private readonly ItemFollowerNotifier _notifier;
    private readonly IWorkItemNotificationFacts _work;

    public BoardItemStatusChangedFollowConsumer(ItemFollowerNotifier notifier, IWorkItemNotificationFacts work)
    {
        _notifier = notifier;
        _work = work;
    }

    public async Task Consume(ConsumeContext<BoardItemFieldValueChangedIntegrationEvent> context)
    {
        var msg = context.Message;
        if (msg.AccountId is not { } accountId || accountId == Guid.Empty || msg.WorkspaceId is not { } workspaceId)
            return;

        var facts = await _work.FindAsync(workspaceId, msg.ItemId, msg.FieldId, context.CancellationToken);
        if (facts is not { ChangedFieldIsStatus: true }) return;

        await _notifier.NotifyFollowersAsync(
            accountId, workspaceId, msg.ItemId, msg.ActorUserId, msg.EventId,
            NotificationTypes.ItemStatusChangedProducedType,
            facts.StatusName is null ? "An item you follow changed status" : $"An item you follow is now {facts.StatusName}",
            facts.StatusName, [], DateTimeOffset.UtcNow, context.CancellationToken);
    }
}

[OrderingNotApplicable("Each comment notifies independently, keyed by the comment event and person; notifications never supersede each other.")]
public sealed class CommentCreatedFollowConsumer : IConsumer<CommentCreatedIntegrationEvent>
{
    public const string ReplyTitle = "New reply to a thread you are in";
    public const string PageCommentTitle = "New comment on a page you follow";

    private readonly ItemFollowerNotifier _notifier;
    private readonly IWorkItemNotificationFacts _work;
    private readonly CommentThreadNotifier _threads;

    public CommentCreatedFollowConsumer(ItemFollowerNotifier notifier, IWorkItemNotificationFacts work, CommentThreadNotifier threads)
    {
        _notifier = notifier;
        _work = work;
        _threads = threads;
    }

    public async Task Consume(ConsumeContext<CommentCreatedIntegrationEvent> context)
    {
        var msg = context.Message;
        if (msg.WorkspaceId is { } commentWorkspaceId)
        {
            await _notifier.MarkMentionsRepliedAsync(
                commentWorkspaceId, msg.TargetType, msg.TargetId, msg.AuthorId, DateTimeOffset.UtcNow, context.CancellationToken);
        }

        if (msg.AccountId is not { } accountId || accountId == Guid.Empty || msg.WorkspaceId is not { } workspaceId)
            return;

        var ct = context.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var excerpt = ItemFollowerNotifier.Excerpt(msg.Body);

        // A reply is told to the people of its thread (UC-COL-D11, L8); they then hear nothing more of the same comment.
        IReadOnlyList<Guid> replyTo = msg.ParentCommentId is { } parentId
            ? await _threads.ReplyRecipientsAsync(parentId, msg.CommentId, msg.AuthorId, ct)
            : [];

        if (msg.TargetType == ItemFollowerNotifier.BoardItemKind)
        {
            var facts = await _work.FindAsync(workspaceId, msg.TargetId, null, ct);
            if (facts is null) return;

            if (replyTo.Count > 0)
            {
                await _notifier.NotifyAsync(
                    accountId, workspaceId, msg.TargetId, msg.AuthorId, msg.EventId,
                    NotificationTypes.CommentRepliedProducedType, ReplyTitle, excerpt, replyTo, now, ct);
            }

            await _notifier.NotifyFollowersAsync(
                accountId, workspaceId, msg.TargetId, msg.AuthorId, msg.EventId,
                NotificationTypes.ItemCommentedProducedType, $"New comment on {facts.Title}",
                excerpt, replyTo, now, ct);
            return;
        }

        if (msg.TargetType != CommentThreadNotifier.PageKind) return;

        // A page commenter follows the page (UC-COL-B17), so later comments reach them.
        await _threads.EnsureFollowingPageAsync(accountId, workspaceId, msg.TargetId, msg.AuthorId, now, ct);

        if (replyTo.Count > 0)
        {
            await _threads.NotifyOnPageAsync(
                accountId, workspaceId, msg.TargetId, msg.AuthorId, msg.EventId,
                NotificationTypes.CommentRepliedProducedType, ReplyTitle, excerpt, replyTo, now, ct);
        }

        var followers = await _threads.PageFollowersAsync(msg.TargetId, msg.AuthorId, replyTo, ct);
        await _threads.NotifyOnPageAsync(
            accountId, workspaceId, msg.TargetId, msg.AuthorId, msg.EventId,
            NotificationTypes.PageCommentedProducedType, PageCommentTitle, excerpt, followers, now, ct);
    }
}

[OrderingNotApplicable("Each reminder notifies independently, keyed by the reminder event and person; notifications never supersede each other.")]
public sealed class BoardItemOwnersRemindedNotificationConsumer : IConsumer<BoardItemOwnersRemindedIntegrationEvent>
{
    public const string Title = "Asked for an update";

    private readonly ItemFollowerNotifier _notifier;

    public BoardItemOwnersRemindedNotificationConsumer(ItemFollowerNotifier notifier) => _notifier = notifier;

    public async Task Consume(ConsumeContext<BoardItemOwnersRemindedIntegrationEvent> context)
    {
        var msg = context.Message;

        // Each person in charge is told who waits on them; the sender never hears their own reminder.
        await _notifier.NotifyAsync(
            msg.AccountIdValue, msg.WorkspaceIdValue, msg.ItemId, msg.SenderUserId, msg.EventId,
            NotificationTypes.ItemReminderProducedType, Title, null,
            msg.RecipientUserIds.Where(id => id != msg.SenderUserId).ToList(), msg.OccurredAt, context.CancellationToken);
    }
}
