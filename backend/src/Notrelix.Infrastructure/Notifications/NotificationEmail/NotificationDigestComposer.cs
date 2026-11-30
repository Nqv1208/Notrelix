using Notrelix.Application.Features.Collaboration.Notifications.ChatDigest;
using Notrelix.Application.Features.Collaboration.Notifications.Email;
using Notrelix.Application.Features.Identity.Public.DeliveryAddresses;
using Notrelix.Application.Features.Identity.Public.Queries;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Infrastructure.Configuration;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Notifications;

namespace Notrelix.Infrastructure.Notifications.NotificationEmail;

/// <summary>What one pass of the daily digest did, for the log and the tests.</summary>
public sealed record NotificationDigestRunResult(int People, int Queued, int AlreadyQueued, int Off, int NoAddress, int Held = 0)
{
    public static readonly NotificationDigestRunResult Empty = new(0, 0, 0, 0, 0);

    public NotificationDigestRunResult Plus(NotificationDigestRunResult other) => new(
        People + other.People, Queued + other.Queued, AlreadyQueued + other.AlreadyQueued, Off + other.Off, NoAddress + other.NoAddress,
        Held + other.Held);
}

/// <summary>
/// The daily digest of notifications (UC-COL-D14). For one completed 24-hour window (the same UTC window as the chat digest, UC-CHT-H09) it
/// finds each person and Workspace with notifications still unread (not read, done, archived, dismissed or snoozed) created in the window,
/// and for each person who turned the <c>digest</c> email on (off by default) queues ONE email on the shared email outbox listing the first
/// lines and the count. Chat notifications are left to the chat digest. The key <c>notification-digest:{workspace}:{user}:{window}</c> is
/// unique, so a repeated pass or a second instance queues one digest at most; a person without an address (a Guest) gets none.
/// </summary>
public sealed class NotificationDigestComposer(
    ApplicationDbContext context,
    IActorLookupService actors,
    IIdentityUserFacts identity,
    IMemberDeliveryAddresses addresses,
    IOptions<FrontendOptions> frontend,
    NotificationQuietHoursGate quietHours,
    ILogger<NotificationDigestComposer> logger)
{
    public const string SourceContext = "collaboration";
    public const string TemplateKey = "collaboration.digest";

    private const string BoardItemKind = "work-management.board-item";
    private const string BoardKind = "work-management.board";
    private const string PageKind = "documents.page";

    public static string DeduplicationKey(Guid workspaceId, Guid userId, ChatDigestWindow window) =>
        $"notification-digest:{workspaceId:N}:{userId:N}:{window.Key}";

    private sealed record Person(Guid WorkspaceId, Guid UserId);

    private sealed class Unread
    {
        public Guid WorkspaceId { get; init; }
        public Guid UserId { get; init; }
        public string Type { get; init; } = string.Empty;
        public Guid? ActorUserId { get; init; }
        public string? ResourceKind { get; init; }
        public Guid? ResourceId { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    public async Task<NotificationDigestRunResult> RunAsync(
        ChatDigestWindow window, int maxItems, int batchSize, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var total = NotificationDigestRunResult.Empty;
        var skip = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var people = await UnreadIn(window, now)
                .Select(x => new { x.WorkspaceId, x.UserId })
                .Distinct()
                .OrderBy(x => x.WorkspaceId)
                .ThenBy(x => x.UserId)
                .Skip(skip)
                .Take(batchSize)
                .ToListAsync(cancellationToken);
            if (people.Count == 0)
                break;

            total = total.Plus(await RunBatchAsync(
                people.Select(p => new Person(p.WorkspaceId, p.UserId)).ToList(), window, maxItems, now, cancellationToken));
            skip += people.Count;
            if (people.Count < batchSize)
                break;
        }

        return total;
    }

    private IQueryable<Unread> UnreadIn(ChatDigestWindow window, DateTimeOffset now) =>
        from item in context.NotificationItems.AsNoTracking()
        join recipient in context.NotificationRecipients.AsNoTracking() on item.Id equals recipient.NotificationId
        where item.SourceContext != "chat"
              && !item.NotificationType.StartsWith("chat.")
              && item.Status == NotificationItemStatus.Active
              && item.DeletedAt == null
              && item.CreatedAt >= window.Start && item.CreatedAt < window.End
              && recipient.WorkspaceId != Guid.Empty
              && recipient.ReadAt == null && recipient.DoneAt == null && recipient.ArchivedAt == null && recipient.DismissedAt == null
              && (recipient.SnoozedUntil == null || recipient.SnoozedUntil <= now)
        select new Unread
        {
            WorkspaceId = recipient.WorkspaceId,
            UserId = recipient.RecipientUserId,
            Type = item.NotificationType,
            ActorUserId = item.ActorUserId,
            ResourceKind = item.ResourceKind,
            ResourceId = item.ResourceId,
            CreatedAt = item.CreatedAt,
        };

    private async Task<NotificationDigestRunResult> RunBatchAsync(
        IReadOnlyList<Person> people, ChatDigestWindow window, int maxItems, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var userIds = people.Select(p => p.UserId).Distinct().ToList();
        var sets = await context.NotificationPreferenceSets.AsNoTracking()
            .Include(s => s.Entries)
            .Where(s => userIds.Contains(s.UserId))
            .ToListAsync(cancellationToken);
        var keys = people.ToDictionary(p => p, p => DeduplicationKey(p.WorkspaceId, p.UserId, window));
        var keyList = keys.Values.ToList();
        var queued = (await context.EmailOutboxMessages.AsNoTracking()
                .Where(m => keyList.Contains(m.DeduplicationKey))
                .Select(m => m.DeduplicationKey)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        var quiet = await quietHours.QuietNowAsync(now, cancellationToken);
        var result = new NotificationDigestRunResult(people.Count, 0, 0, 0, 0);
        foreach (var person in people)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Inside quiet hours the digest waits; a later pass of the same window sends it (UC-COL-G13).
            if (quiet.Contains(person.UserId))
            {
                result = result with { Held = result.Held + 1 };
                continue;
            }

            if (queued.Contains(keys[person]))
            {
                result = result with { AlreadyQueued = result.AlreadyQueued + 1 };
                continue;
            }

            var set = sets.FirstOrDefault(s => s.UserId == person.UserId);
            var on = set?.IsEnabled(NotificationTypes.Digest, NotificationChannels.Email)
                ?? NotificationPreferenceDefaults.IsEnabled(NotificationTypes.Digest, NotificationChannels.Email);
            if (!on)
            {
                result = result with { Off = result.Off + 1 };
                continue;
            }

            var outcome = await ComposeForAsync(person, keys[person], window, maxItems, now, cancellationToken);
            result = outcome switch
            {
                Outcome.Queued => result with { Queued = result.Queued + 1 },
                Outcome.Duplicate => result with { AlreadyQueued = result.AlreadyQueued + 1 },
                Outcome.NoAddress => result with { NoAddress = result.NoAddress + 1 },
                _ => result with { Off = result.Off + 1 },
            };
        }

        return result;
    }

    private enum Outcome { Nothing, Queued, Duplicate, NoAddress }

    private async Task<Outcome> ComposeForAsync(
        Person person, string key, ChatDigestWindow window, int maxItems, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var found = await addresses.FindAsync(person.WorkspaceId, [person.UserId], cancellationToken);
        if (!found.TryGetValue(person.UserId, out var email) || string.IsNullOrWhiteSpace(email))
            return Outcome.NoAddress;

        var locale = await identity.FindLocaleAsync(person.UserId, cancellationToken);
        var unread = (await UnreadIn(window, now)
                .Where(x => x.WorkspaceId == person.WorkspaceId && x.UserId == person.UserId)
                .OrderByDescending(x => x.CreatedAt)
                .ToListAsync(cancellationToken))
            .Where(x => NotificationEmailMessage.Headline(locale, x.Type, null) is not null)
            .ToList();
        if (unread.Count == 0)
            return Outcome.Nothing;
        var shown = unread.Take(maxItems).ToList();

        var actorIds = shown.Select(x => x.ActorUserId).OfType<Guid>().Distinct().ToList();
        var names = actorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await actors.FindManyAsync(actorIds, cancellationToken)).ToDictionary(a => a.UserId, a => a.Name);
        var targets = await TargetsAsync(shown, cancellationToken);
        var lines = new List<NotificationDigestLine>();
        foreach (var row in shown)
        {
            var headline = NotificationEmailMessage.Headline(locale, row.Type, row.ActorUserId is { } a ? names.GetValueOrDefault(a) : null)!;
            lines.Add(new NotificationDigestLine(headline, row.ResourceId is { } id ? targets.GetValueOrDefault(id) : null));
        }

        var workspaceName = await context.Workspaces.AsNoTracking()
            .Where(w => w.Id == person.WorkspaceId)
            .Select(w => w.Name)
            .FirstOrDefaultAsync(cancellationToken) ?? "Notrelix";
        var workspaceUrl = $"{frontend.Value.AppBaseUrl.ToString().TrimEnd('/')}/workspaces/{person.WorkspaceId}";
        var rendered = NotificationDigestMessage.Render(locale, new NotificationDigestContent(
            workspaceName, lines, unread.Count, $"{workspaceUrl}/inbox", $"{workspaceUrl}/account/notifications"));

        // A unique violation aborts a PostgreSQL transaction, so each digest is saved behind a savepoint the pass can return to.
        var transaction = context.Database.CurrentTransaction;
        if (transaction is not null)
            await transaction.CreateSavepointAsync("notification_digest", cancellationToken);
        try
        {
            context.EmailOutboxMessages.Add(EmailOutboxMessage.CreateRendered(
                new QueueRenderedEmailRequest(
                    DeduplicationKey: key,
                    RecipientEmail: email,
                    RecipientName: null,
                    Subject: rendered.Subject,
                    BodyHtml: rendered.BodyHtml,
                    BodyText: rendered.BodyText,
                    WorkspaceId: person.WorkspaceId,
                    RecipientUserId: person.UserId,
                    SourceContext: SourceContext,
                    TemplateKey: TemplateKey),
                now));
            await context.SaveChangesAsync(cancellationToken);
            return Outcome.Queued;
        }
        catch (DbUpdateException ex) when (IsDuplicate(ex))
        {
            await ReturnAsync(transaction, cancellationToken);
            logger.LogDebug("Notification digest {Key} was queued by another instance", key);
            return Outcome.Duplicate;
        }
        catch (Exception ex) when (ex is DbUpdateException or ArgumentException or InvalidOperationException)
        {
            // One digest that cannot be queued must not stop the others; the next pass of the same window tries it again.
            await ReturnAsync(transaction, cancellationToken);
            logger.LogWarning(ex, "Notification digest {Key} could not be queued", key);
            return Outcome.Nothing;
        }
    }

    private async Task<Dictionary<Guid, NotificationEmailTarget>> TargetsAsync(IReadOnlyList<Unread> rows, CancellationToken cancellationToken)
    {
        List<Guid> Ids(string kind) => rows.Where(r => r.ResourceKind == kind && r.ResourceId is not null)
            .Select(r => r.ResourceId!.Value).Distinct().ToList();
        var targets = new Dictionary<Guid, NotificationEmailTarget>();
        var itemIds = Ids(BoardItemKind);
        if (itemIds.Count > 0)
        {
            foreach (var i in await context.BoardItems.AsNoTracking()
                         .Where(i => itemIds.Contains(i.Id) && i.DeletedAt == null)
                         .Select(i => new { i.Id, i.ItemKey, i.Name })
                         .ToListAsync(cancellationToken))
                targets[i.Id] = new NotificationEmailTarget(i.ItemKey, i.Name);
        }

        var pageIds = Ids(PageKind);
        if (pageIds.Count > 0)
        {
            foreach (var p in await context.Pages.AsNoTracking()
                         .Where(p => pageIds.Contains(p.Id) && p.DeletedAt == null)
                         .Select(p => new { p.Id, p.Title })
                         .ToListAsync(cancellationToken))
                targets[p.Id] = new NotificationEmailTarget(null, p.Title);
        }

        var boardIds = Ids(BoardKind);
        if (boardIds.Count > 0)
        {
            foreach (var b in await context.Boards.AsNoTracking()
                         .Where(b => boardIds.Contains(b.Id) && b.DeletedAt == null)
                         .Select(b => new { b.Id, b.Title })
                         .ToListAsync(cancellationToken))
                targets[b.Id] = new NotificationEmailTarget(null, b.Title);
        }

        return targets;
    }

    private async Task ReturnAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction, CancellationToken cancellationToken)
    {
        if (transaction is not null)
            await transaction.RollbackToSavepointAsync("notification_digest", cancellationToken);
        foreach (var entry in context.ChangeTracker.Entries<EmailOutboxMessage>().Where(e => e.State == EntityState.Added).ToList())
            entry.State = EntityState.Detached;
    }

    private static bool IsDuplicate(DbUpdateException ex)
    {
        if (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            return true;

        var message = ex.InnerException?.Message ?? ex.Message;
        return message.Contains("23505", StringComparison.Ordinal);
    }
}
