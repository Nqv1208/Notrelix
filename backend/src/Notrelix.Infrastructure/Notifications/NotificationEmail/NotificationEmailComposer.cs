using Notrelix.Application.Features.Collaboration.Notifications.Email;
using Notrelix.Application.Features.Identity.Public.DeliveryAddresses;
using Notrelix.Application.Features.Identity.Public.Queries;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Infrastructure.Configuration;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Notifications;

namespace Notrelix.Infrastructure.Notifications.NotificationEmail;

/// <summary>What one pass of the notification email job did, for the log and the tests.</summary>
public sealed record NotificationEmailRunResult(int Looked, int Queued, int Settled, int Duplicates)
{
    public static readonly NotificationEmailRunResult Empty = new(0, 0, 0, 0);
}

/// <summary>
/// Emails each new notification to its recipient when the recipient left email on for its type (UC-COL-D13). A pass takes the recipient rows
/// not yet settled (<see cref="NotificationRecipientRecord.EmailHandledAt"/> is null), oldest first, and settles each one: it queues ONE email on
/// the shared email outbox (the one mail path: <c>EmailDispatcher</c> sends it, retries a failure and dead-letters it; the notification stays
/// in the Inbox whatever happens to the mail), or it finds that no email goes. No email goes when the notification is gone or cancelled, the
/// person already read, finished, archived or dismissed it, its type has no email (chat has its own digest, UC-CHT-H09), the person's email
/// cell for the type is off (the default is on for assigned, mention, approval and invitation), the person has no delivery address (a Guest),
/// or it is older than <c>maxAge</c>. A person inside their quiet hours (UC-COL-G13) is skipped until the window ends. The outbox key <c>notification-email:{recipient row}</c> is unique, so a repeated pass or a second
/// instance queues one email at most.
/// </summary>
public sealed class NotificationEmailComposer(
    ApplicationDbContext context,
    IActorLookupService actors,
    IIdentityUserFacts identity,
    IMemberDeliveryAddresses addresses,
    IOptions<FrontendOptions> frontend,
    NotificationQuietHoursGate quietHours,
    ILogger<NotificationEmailComposer> logger)
{
    public const string SourceContext = "collaboration";
    public const string TemplateKey = "collaboration.notification";

    private const string BoardItemKind = "work-management.board-item";
    private const string BoardKind = "work-management.board";
    private const string PageKind = "documents.page";

    public static string DeduplicationKey(Guid recipientRowId) => $"notification-email:{recipientRowId:N}";

    private sealed record Row(NotificationRecipientRecord Recipient, NotificationItemRecord? Item);

    public async Task<NotificationEmailRunResult> RunAsync(int batchSize, TimeSpan maxAge, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // A person inside their quiet hours keeps their rows unsettled; the first pass after the window sends them (UC-COL-G13).
        var quiet = (await quietHours.QuietNowAsync(now, cancellationToken)).ToList();
        var recipients = await context.NotificationRecipients
            .Where(r => r.EmailHandledAt == null && r.CreatedAt <= now && !quiet.Contains(r.RecipientUserId))
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
        if (recipients.Count == 0)
            return NotificationEmailRunResult.Empty;

        var notificationIds = recipients.Select(r => r.NotificationId).Distinct().ToList();
        var items = await context.NotificationItems.AsNoTracking()
            .Where(n => notificationIds.Contains(n.Id))
            .ToDictionaryAsync(n => n.Id, cancellationToken);
        var rows = recipients.Select(r => new Row(r, items.GetValueOrDefault(r.NotificationId))).ToList();

        var sendable = new List<Row>();
        foreach (var row in rows)
        {
            if (Sendable(row, maxAge, now))
                sendable.Add(row);
            else
                row.Recipient.MarkEmailHandled(now);
        }

        if (sendable.Count > 0)
        {
            var userIds = sendable.Select(r => r.Recipient.RecipientUserId).Distinct().ToList();
            var sets = await context.NotificationPreferenceSets.AsNoTracking()
                .Include(s => s.Entries)
                .Where(s => userIds.Contains(s.UserId))
                .ToListAsync(cancellationToken);
            var wanted = sendable
                .Where(r => EmailIsOn(sets.FirstOrDefault(s => s.UserId == r.Recipient.RecipientUserId), r.Item!.NotificationType))
                .ToList();
            foreach (var row in sendable.Except(wanted))
                row.Recipient.MarkEmailHandled(now);
            sendable = wanted;
        }

        // Rows that send nothing are settled in one save.
        await context.SaveChangesAsync(cancellationToken);
        var result = new NotificationEmailRunResult(rows.Count, 0, rows.Count - sendable.Count, 0);
        if (sendable.Count == 0)
            return result;

        var facts = await FactsAsync(sendable, cancellationToken);
        foreach (var row in sendable)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = await QueueAsync(row, facts, now, cancellationToken);
            result = outcome switch
            {
                Outcome.Queued => result with { Queued = result.Queued + 1 },
                Outcome.Duplicate => result with { Duplicates = result.Duplicates + 1 },
                _ => result with { Settled = result.Settled + 1 },
            };
        }

        return result;
    }

    private static bool Sendable(Row row, TimeSpan maxAge, DateTimeOffset now)
    {
        var (recipient, item) = (row.Recipient, row.Item);
        if (item is null || item.Status != NotificationItemStatus.Active || item.DeletedAt is not null)
            return false;
        if (recipient.ReadAt is not null || recipient.DoneAt is not null || recipient.ArchivedAt is not null || recipient.DismissedAt is not null)
            return false;
        if (recipient.WorkspaceId == Guid.Empty || recipient.CreatedAt < now - maxAge)
            return false;
        // Chat notifications reach email through the chat digest only.
        if (item.SourceContext == "chat" || item.NotificationType.StartsWith("chat.", StringComparison.Ordinal))
            return false;
        return NotificationTypes.FromProducedType(item.NotificationType) is not null;
    }

    private static bool EmailIsOn(NotificationPreferenceSet? set, string producedType)
    {
        var type = NotificationTypes.FromProducedType(producedType)!;
        return set?.IsEnabled(type, NotificationChannels.Email) ?? NotificationPreferenceDefaults.IsEnabled(type, NotificationChannels.Email);
    }

    private sealed record Facts(
        IReadOnlyDictionary<Guid, string> Workspaces,
        IReadOnlyDictionary<Guid, string> Actors,
        IReadOnlyDictionary<Guid, (Guid BoardId, string? Key, string Name)> Items,
        IReadOnlyDictionary<Guid, string> Pages,
        IReadOnlyDictionary<Guid, string> Boards,
        IReadOnlyDictionary<(Guid Workspace, Guid User), string> Addresses,
        IReadOnlyDictionary<Guid, string?> Locales);

    private async Task<Facts> FactsAsync(IReadOnlyList<Row> rows, CancellationToken cancellationToken)
    {
        var workspaceIds = rows.Select(r => r.Recipient.WorkspaceId).Distinct().ToList();
        var workspaces = await context.Workspaces.AsNoTracking()
            .Where(w => workspaceIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, w => w.Name, cancellationToken);

        var actorIds = rows.Select(r => r.Item!.ActorUserId).OfType<Guid>().Distinct().ToList();
        var people = actorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await actors.FindManyAsync(actorIds, cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);

        List<Guid> Ids(string kind) => rows
            .Where(r => r.Item!.ResourceKind == kind && r.Item.ResourceId is not null)
            .Select(r => r.Item!.ResourceId!.Value)
            .Distinct()
            .ToList();
        var itemIds = Ids(BoardItemKind);
        var pageIds = Ids(PageKind);
        var boardIds = Ids(BoardKind);
        var boardItems = itemIds.Count == 0
            ? new Dictionary<Guid, (Guid, string?, string)>()
            : (await context.BoardItems.AsNoTracking()
                    .Where(i => itemIds.Contains(i.Id) && i.DeletedAt == null)
                    .Select(i => new { i.Id, i.BoardId, i.ItemKey, i.Name })
                    .ToListAsync(cancellationToken))
                .ToDictionary(i => i.Id, i => (i.BoardId, i.ItemKey, i.Name));
        var pages = pageIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await context.Pages.AsNoTracking()
                .Where(p => pageIds.Contains(p.Id) && p.DeletedAt == null)
                .ToDictionaryAsync(p => p.Id, p => p.Title, cancellationToken);
        var boards = boardIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await context.Boards.AsNoTracking()
                .Where(b => boardIds.Contains(b.Id) && b.DeletedAt == null)
                .ToDictionaryAsync(b => b.Id, b => b.Title, cancellationToken);

        var addressBook = new Dictionary<(Guid, Guid), string>();
        foreach (var group in rows.GroupBy(r => r.Recipient.WorkspaceId))
        {
            var found = await addresses.FindAsync(
                group.Key, group.Select(r => r.Recipient.RecipientUserId).Distinct().ToList(), cancellationToken);
            foreach (var (userId, email) in found)
                addressBook[(group.Key, userId)] = email;
        }

        var locales = new Dictionary<Guid, string?>();
        foreach (var userId in rows.Select(r => r.Recipient.RecipientUserId).Distinct())
            locales[userId] = await identity.FindLocaleAsync(userId, cancellationToken);

        return new Facts(workspaces, people, boardItems, pages, boards, addressBook, locales);
    }

    private enum Outcome { Settled, Queued, Duplicate }

    private async Task<Outcome> QueueAsync(Row row, Facts facts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (recipient, item) = (row.Recipient, row.Item!);
        var workspaceId = recipient.WorkspaceId;
        if (!facts.Addresses.TryGetValue((workspaceId, recipient.RecipientUserId), out var email))
            return await SettleAsync(recipient, now, cancellationToken);

        var baseUrl = frontend.Value.AppBaseUrl.ToString().TrimEnd('/');
        var workspaceUrl = $"{baseUrl}/workspaces/{workspaceId}";
        NotificationEmailTarget? target = null;
        var openUrl = $"{workspaceUrl}/inbox";
        if (item.ResourceId is { } resourceId)
        {
            if (item.ResourceKind == BoardItemKind && facts.Items.TryGetValue(resourceId, out var boardItem))
            {
                target = new NotificationEmailTarget(boardItem.Key, boardItem.Name);
                openUrl = $"{workspaceUrl}/boards/{boardItem.BoardId}?item={resourceId}";
            }
            else if (item.ResourceKind == PageKind && facts.Pages.TryGetValue(resourceId, out var pageTitle))
            {
                target = new NotificationEmailTarget(null, pageTitle);
                openUrl = $"{workspaceUrl}/docs/{resourceId}";
            }
            else if (item.ResourceKind == BoardKind && facts.Boards.TryGetValue(resourceId, out var boardTitle))
            {
                target = new NotificationEmailTarget(null, boardTitle);
                openUrl = $"{workspaceUrl}/boards/{resourceId}";
            }
        }

        var rendered = NotificationEmailMessage.Render(
            facts.Locales.GetValueOrDefault(recipient.RecipientUserId),
            new NotificationEmailContent(
                item.NotificationType,
                item.ActorUserId is { } actorId ? facts.Actors.GetValueOrDefault(actorId) : null,
                facts.Workspaces.GetValueOrDefault(workspaceId) ?? "Notrelix",
                target,
                item.Body,
                openUrl,
                $"{workspaceUrl}/account/notifications"));
        if (rendered is null)
            return await SettleAsync(recipient, now, cancellationToken);

        // A unique violation aborts a PostgreSQL transaction, so each email is saved behind a savepoint the pass can return to.
        var transaction = context.Database.CurrentTransaction;
        if (transaction is not null)
            await transaction.CreateSavepointAsync("notification_email", cancellationToken);
        try
        {
            context.EmailOutboxMessages.Add(EmailOutboxMessage.CreateRendered(
                new QueueRenderedEmailRequest(
                    DeduplicationKey: DeduplicationKey(recipient.Id),
                    RecipientEmail: email,
                    RecipientName: null,
                    Subject: rendered.Subject,
                    BodyHtml: rendered.BodyHtml,
                    BodyText: rendered.BodyText,
                    WorkspaceId: workspaceId,
                    RecipientUserId: recipient.RecipientUserId,
                    SourceContext: SourceContext,
                    TemplateKey: TemplateKey,
                    SourceEventId: item.SourceEventId),
                now));
            recipient.MarkEmailHandled(now);
            await context.SaveChangesAsync(cancellationToken);
            return Outcome.Queued;
        }
        catch (DbUpdateException ex) when (IsDuplicate(ex))
        {
            // Another instance queued this email first; the unique key is the guarantee, and that instance settles the row.
            await ReturnToSavepointAsync(transaction, recipient, cancellationToken);
            logger.LogDebug("Notification email of recipient row {RecipientId} was queued by another instance", recipient.Id);
            return Outcome.Duplicate;
        }
        catch (Exception ex) when (ex is DbUpdateException or ArgumentException or InvalidOperationException)
        {
            // One email that cannot be queued must not stop the queue: the row is settled without mail (it stays in the Inbox) and the pass goes on.
            await ReturnToSavepointAsync(transaction, recipient, cancellationToken);
            logger.LogWarning(ex, "Notification email of recipient row {RecipientId} could not be queued; settled without email", recipient.Id);
            return await SettleAsync(recipient, now, cancellationToken);
        }
    }

    private async Task ReturnToSavepointAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction,
        NotificationRecipientRecord recipient,
        CancellationToken cancellationToken)
    {
        if (transaction is not null)
            await transaction.RollbackToSavepointAsync("notification_email", cancellationToken);
        foreach (var entry in context.ChangeTracker.Entries<EmailOutboxMessage>().Where(e => e.State == EntityState.Added).ToList())
            entry.State = EntityState.Detached;
        context.Entry(recipient).State = EntityState.Unchanged;
    }

    private async Task<Outcome> SettleAsync(NotificationRecipientRecord recipient, DateTimeOffset now, CancellationToken cancellationToken)
    {
        recipient.MarkEmailHandled(now);
        // After a return to the savepoint the row is tracked as unchanged with the stamp already in memory, so the column is marked to write.
        context.Entry(recipient).Property(r => r.EmailHandledAt).IsModified = true;
        await context.SaveChangesAsync(cancellationToken);
        return Outcome.Settled;
    }

    private static bool IsDuplicate(DbUpdateException ex)
    {
        if (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            return true;

        var message = ex.InnerException?.Message ?? ex.Message;
        return message.Contains("23505", StringComparison.Ordinal);
    }
}
