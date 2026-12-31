using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Execution;
using Notrelix.Application.Features.WorkManagement.Public.IssueMirror;

namespace Notrelix.Application.Features.Integrations.Repositories.Sync;

/// <summary>What an item edit has to send to GitHub. A null member is not sent.</summary>
public sealed record IssuePush(
    Guid IssueLinkId, Guid RepositoryLinkId, Guid ConnectionId, string Repository, int IssueNumber,
    string? Title, string? Body, bool? Closed, long ItemVersion);

/// <summary>
/// UC-WM-Q03: keeps a GitHub issue and its board item alike, both ways. Every write runs as the person who linked the
/// repository, checked at that moment. A field changed on both sides keeps the Notrelix value. Nothing here deletes an
/// item. The caller owns the transaction and saves.
/// </summary>
public sealed class RepositoryIssueSync(
    IIntegrationDbContext context,
    IIntegrationExecutionPrincipal principal,
    IWorkIssueMirror mirror,
    IDateTimeProvider clock)
{
    /// <summary>GitHub refuses a longer title.</summary>
    private const int ProviderTitleMaxLength = 256;
    private static readonly TimeSpan RetryAfterRefusal = TimeSpan.FromMinutes(5);

    public async Task ApplyAsync(RepositoryLink repository, string action, RepositoryIssue issue, CancellationToken cancellationToken)
    {
        if (repository.BoardId is not { } boardId) return;
        var link = await FindAsync(repository, issue.Number, cancellationToken);
        if (action is "deleted" or "transferred")
        {
            link?.Detach();
            return;
        }

        if (link is null)
        {
            // Deliveries overtake each other, so whichever comes first makes the item: it holds the newest text then.
            if (CreatedSinceSync(repository, action, issue)) await CreateAsync(repository, boardId, issue, imported: false, cancellationToken);
            return;
        }

        link.Rehome(repository.Id);
        // "opened" is the oldest state an issue had: a pair that exists already holds it or something newer.
        if (action == "opened" || link.Detached || issue.UpdatedAt < link.IssueUpdatedAt) return;
        var item = await mirror.ReadAsync(repository.WorkspaceId, link.ItemId, cancellationToken);
        if (item is null)
        {
            link.Detach();
            return;
        }

        // An item that left the chosen board is paused: the issue writes nothing there.
        if (item.BoardId != boardId || item.Archived) return;
        if (await ActorAsync(repository, a => mirror.MayUpdateAsync(a, item.Id, cancellationToken), cancellationToken) is not { } actor)
            return;

        var title = RepositoryIssueText.Title(issue.Title, mirror.TitleMaxLength);
        var body = RepositoryIssueText.Body(issue.Body, mirror.DescriptionMaxLength);
        var titleIn = RepositoryIssueText.Hash(title);
        var bodyIn = RepositoryIssueText.Hash(body);
        var titleHere = TitleHash(item.Title);
        var bodyHere = BodyHash(item.Description);

        // Per field: equal to what was agreed is an echo; changed only at GitHub applies; changed on both keeps ours.
        var takeTitle = titleIn != link.TitleHash && titleIn != titleHere && titleHere == link.TitleHash && title.Length > 0;
        var takeBody = bodyIn != link.BodyHash && bodyIn != bodyHere && bodyHere == link.BodyHash;
        var takeClosed = issue.Closed != link.Closed && issue.Closed != item.Completed && item.Completed == link.Closed;
        var titleAgreed = takeTitle || titleIn == titleHere;
        var bodyAgreed = takeBody || bodyIn == bodyHere;
        if ((titleIn != link.TitleHash && !titleAgreed) || (bodyIn != link.BodyHash && !bodyAgreed))
            link.NoteConflict(clock.UtcNow);

        if (takeTitle || takeBody || takeClosed)
        {
            item = await mirror.ApplyAsync(actor, item.Id, new MirrorItemChange(
                takeTitle ? title : null, takeBody && body.Length > 0 ? body : null, takeBody,
                takeClosed ? issue.Closed : null), cancellationToken) ?? item;
        }

        var closed = takeClosed || issue.Closed == item.Completed ? issue.Closed : link.Closed;
        var titleNow = titleAgreed ? titleIn : link.TitleHash;
        var bodyNow = bodyAgreed ? bodyIn : link.BodyHash;
        var settled = TitleHash(item.Title) == titleNow && BodyHash(item.Description) == bodyNow && item.Completed == closed;
        link.Agree(
            titleNow, bodyNow, closed,
            titleAgreed ? RepositoryIssueText.Lossy(issue.Title, title) : link.TitleFrozen,
            bodyAgreed ? RepositoryIssueText.Lossy(issue.Body, body) : link.BodyFrozen,
            settled ? item.Version : 0, issue.UpdatedAt);
    }

    /// <summary>Issues from before the board was chosen stay out. GitHub's times are whole seconds.</summary>
    private static bool CreatedSinceSync(RepositoryLink repository, string action, RepositoryIssue issue)
        => repository.SyncStartedAt is { } since && issue.CreatedAt != default
            ? issue.CreatedAt >= since.AddTicks(-(since.Ticks % TimeSpan.TicksPerSecond))
            : action == "opened";

    /// <summary>Mirrors an issue that has no item yet. False when nothing was created.</summary>
    public async Task<bool> CreateAsync(
        RepositoryLink repository, Guid boardId, RepositoryIssue issue, bool imported, CancellationToken cancellationToken)
    {
        if (await ActorAsync(repository, a => mirror.MayCreateAsync(a, boardId, cancellationToken), cancellationToken) is not { } actor)
            return false;

        var title = RepositoryIssueText.Title(issue.Title, mirror.TitleMaxLength);
        if (title.Length == 0) title = $"{repository.Repository}#{issue.Number}";
        var body = RepositoryIssueText.Body(issue.Body, mirror.DescriptionMaxLength);
        var item = await mirror.CreateAsync(
            actor, boardId, title, body.Length > 0 ? body : null, issue.Closed, imported, cancellationToken);
        if (item is null) return false;

        var link = RepositoryIssueLink.Create(
            actor.AccountId, actor.WorkspaceId, repository.Id, issue.Number, item.Id, actor.UserId, clock.UtcNow);
        link.Agree(
            TitleHash(item.Title), BodyHash(item.Description), issue.Closed,
            RepositoryIssueText.Lossy(issue.Title, title), RepositoryIssueText.Lossy(issue.Body, body),
            item.Completed == issue.Closed ? item.Version : 0, issue.UpdatedAt);
        context.RepositoryIssueLinks.Add(link);
        return true;
    }

    /// <summary>
    /// Mirrors the issues of one page that have no pair yet. Stops at the first one that cannot be created, with a
    /// stable code saying why.
    /// </summary>
    public async Task<(int Created, string? Error)> ImportAsync(
        RepositoryLink repository, IReadOnlyList<RepositoryIssue> issues, CancellationToken cancellationToken)
    {
        var created = 0;
        if (repository.BoardId is not { } boardId) return (created, null);
        foreach (var issue in issues.DistinctBy(i => i.Number))
        {
            if (await FindAsync(repository, issue.Number, cancellationToken) is { } pair)
            {
                pair.Rehome(repository.Id);
                continue;
            }

            if (!await CreateAsync(repository, boardId, issue, imported: true, cancellationToken))
                return (created, repository.SyncStoppedReason ?? BoardRefused);
            created++;
        }

        return (created, null);
    }

    /// <summary>The board takes no more items: full, archived, gone or without a group.</summary>
    public const string BoardRefused = "integrations.repository.board-refused";

    /// <summary>
    /// The pair of an issue in this repository, also one made through an earlier link of the same repository.
    /// </summary>
    public async Task<RepositoryIssueLink?> FindAsync(RepositoryLink repository, int number, CancellationToken cancellationToken)
        => await context.RepositoryIssueLinks
            .Where(i => i.WorkspaceId == repository.WorkspaceId && i.IssueNumber == number
                && context.RepositoryLinks.Any(l => l.Id == i.RepositoryLinkId
                    && l.WorkspaceId == repository.WorkspaceId && l.Repository == repository.Repository))
            .OrderByDescending(i => i.RepositoryLinkId == repository.Id).ThenByDescending(i => i.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>What the item's current state has to send, or null after noting that there is nothing to do.</summary>
    public async Task<IssuePush?> PlanPushAsync(Guid issueLinkId, CancellationToken cancellationToken)
    {
        var link = await context.RepositoryIssueLinks.FirstOrDefaultAsync(i => i.Id == issueLinkId && !i.Detached, cancellationToken);
        if (link is null) return null;
        var repository = await context.RepositoryLinks.FirstOrDefaultAsync(
            l => l.Id == link.RepositoryLinkId && l.DeletedAt == null && l.BoardId != null, cancellationToken);
        if (repository is null) return null;
        var item = await mirror.ReadAsync(link.WorkspaceId, link.ItemId, cancellationToken);
        if (item is null)
        {
            link.Detach();
            return null;
        }

        // Off the chosen board the item's text stays in Notrelix until it comes back.
        if (item.BoardId != repository.BoardId) return null;

        var title = RepositoryIssueText.Title(item.Title, ProviderTitleMaxLength);
        var body = RepositoryIssueText.Body(item.Description, mirror.DescriptionMaxLength);
        var sendTitle = !item.Archived && !link.TitleFrozen && title.Length > 0 && TitleHash(item.Title) != link.TitleHash;
        var sendBody = !item.Archived && !link.BodyFrozen && BodyHash(item.Description) != link.BodyHash;
        var sendClosed = !item.Archived && item.Completed != link.Closed;
        if (!sendTitle && !sendBody && !sendClosed)
        {
            link.Agree(link.TitleHash, link.BodyHash, link.Closed, link.TitleFrozen, link.BodyFrozen, item.Version, link.IssueUpdatedAt);
            return null;
        }

        if (await ActorAsync(repository, a => mirror.MayUpdateAsync(a, item.Id, cancellationToken), cancellationToken) is null)
        {
            link.Defer(clock.UtcNow + RetryAfterRefusal);
            return null;
        }

        return new IssuePush(
            link.Id, repository.Id, repository.ConnectionId, repository.Repository, link.IssueNumber,
            sendTitle ? title : null, sendBody ? body : null, sendClosed ? item.Completed : null, item.Version);
    }

    /// <summary>GitHub took the change: it is now what both sides agree on, so its echo does nothing.</summary>
    public async Task SettlePushAsync(IssuePush push, DateTimeOffset issueUpdatedAt, CancellationToken cancellationToken)
    {
        var link = await context.RepositoryIssueLinks.FirstOrDefaultAsync(i => i.Id == push.IssueLinkId, cancellationToken);
        if (link is null) return;
        link.Agree(
            push.Title is null ? link.TitleHash : RepositoryIssueText.Hash(push.Title),
            push.Body is null ? link.BodyHash : RepositoryIssueText.Hash(push.Body),
            push.Closed ?? link.Closed, link.TitleFrozen, link.BodyFrozen, push.ItemVersion, issueUpdatedAt);
    }

    /// <summary>The linker as the actor, or null after saying on the repository why sync stopped.</summary>
    private async Task<MirrorActor?> ActorAsync(
        RepositoryLink repository, Func<MirrorActor, Task<bool>> allowed, CancellationToken cancellationToken)
    {
        var resolved = await principal.ResolveAsync(repository.WorkspaceId, repository.ConnectionId, cancellationToken);
        if (!resolved.Succeeded)
        {
            repository.NoteSync(resolved.TypedErrors[0].Code);
            return null;
        }

        var actor = new MirrorActor(resolved.Data!.AccountId, repository.WorkspaceId, resolved.Data.ConnectorUserId);
        if (!await allowed(actor))
        {
            repository.NoteSync(IntegrationExecutionPrincipal.ConnectorForbidden);
            return null;
        }

        repository.NoteSync(null);
        return actor;
    }

    private string TitleHash(string title) => RepositoryIssueText.Hash(RepositoryIssueText.Title(title, ProviderTitleMaxLength));

    private string BodyHash(string? description)
        => RepositoryIssueText.Hash(RepositoryIssueText.Body(description, mirror.DescriptionMaxLength));
}
