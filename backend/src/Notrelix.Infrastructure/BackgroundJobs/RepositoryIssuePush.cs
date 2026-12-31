using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Application.Features.Integrations.Repositories.Sync;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// One pass over the mirrored items that changed since they were last looked at. An item edit of any kind raises its
/// version, so nothing has to hook each way of editing. Every pair runs on its own, in the system (worker) scope: decide
/// in one transaction, call GitHub outside any, record what it took in another.
/// </summary>
internal sealed class RepositoryIssuePushSweeper(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    IDateTimeProvider clock,
    IGitHubClient github,
    IIntegrationSecretStore secrets,
    RepositoryIssueSync sync,
    ILogger<RepositoryIssuePushSweeper> logger)
{
    private const int BatchSize = 50;
    private static readonly SystemOperationReason Reason = new("Integrations", "Send board item edits to their GitHub issues");
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(5);

    /// <returns>The number of issues written.</returns>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var written = 0;
        foreach (var id in await InScopeAsync(() => DueAsync(ct), ct))
        {
            try
            {
                if (await PushAsync(id, ct)) written++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // A delivery changed the pair first; the next pass decides again.
                logger.LogInformation("Mirrored issue {IssueLinkId} changed while it was sent; it is looked at again", id);
            }
        }

        return written;
    }

    private async Task<List<Guid>> DueAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        // shortcut: compares every live pair each pass; keep a dirty flag once a workspace mirrors tens of thousands.
        return await (
            from pair in context.RepositoryIssueLinks.AsNoTracking()
            join repository in context.RepositoryLinks on pair.RepositoryLinkId equals repository.Id
            join connection in context.IntegrationConnections on repository.ConnectionId equals connection.Id
            join item in context.BoardItems on pair.ItemId equals item.Id
            where !pair.Detached && (pair.NextAttemptAt == null || pair.NextAttemptAt <= now)
                && repository.DeletedAt == null && repository.BoardId != null
                && (repository.ProviderRetryAt == null || repository.ProviderRetryAt <= now)
                && connection.DeletedAt == null
                && (connection.Status == IntegrationConnectionStatus.Active || connection.Status == IntegrationConnectionStatus.Error)
                && item.BoardId == repository.BoardId && item.Version != pair.ItemVersion
            orderby pair.NextAttemptAt, pair.Id
            select pair.Id).Take(BatchSize).ToListAsync(ct);
    }

    private async Task<bool> PushAsync(Guid issueLinkId, CancellationToken ct)
    {
        var (push, token) = await InScopeAsync(async () =>
        {
            var plan = await sync.PlanPushAsync(issueLinkId, ct);
            string? access = null;
            if (plan is not null)
            {
                var connection = await context.IntegrationConnections.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == plan.ConnectionId && c.DeletedAt == null, ct);
                var repository = await context.RepositoryLinks.AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == plan.RepositoryLinkId, ct);
                // The same repository may have been told to wait by the pair before this one.
                if (connection is not null && !(repository?.ProviderRetryAt > clock.UtcNow))
                    access = await IntegrationAccessTokens.ReadAsync(context, secrets, connection, ct);
                // Nothing to send with: it waits like any other failure, so it does not fill every batch.
                if (access is null)
                    (await context.RepositoryIssueLinks.FirstAsync(i => i.Id == plan.IssueLinkId, ct))
                        .Defer(clock.UtcNow + RetryAfterFailure);
            }

            await context.SaveChangesAsync(ct);
            return (plan, access);
        }, ct);
        if (push is null || token is null) return false;

        var answer = await github.UpdateIssueAsync(
            token, push.Repository, push.IssueNumber, push.Title, push.Body, push.Closed, ct);

        await InScopeAsync(async () =>
        {
            var pair = await context.RepositoryIssueLinks.FirstOrDefaultAsync(i => i.Id == push.IssueLinkId, ct);
            var repository = await context.RepositoryLinks.FirstOrDefaultAsync(l => l.Id == push.RepositoryLinkId, ct);
            if (pair is null || repository is null) return 0;
            switch (answer.Outcome)
            {
                case GitHubOutcome.Done:
                    await sync.SettlePushAsync(push, answer.UpdatedAt, ct);
                    break;
                case GitHubOutcome.Gone:
                    pair.Detach();
                    break;
                case GitHubOutcome.RateLimited:
                    repository.DeferProvider(answer.RetryAt);
                    break;
                case GitHubOutcome.Refused:
                    repository.NoteSync("integrations.repository.not-writable");
                    pair.Defer(clock.UtcNow + RetryAfterFailure);
                    break;
                default:
                    pair.Defer(clock.UtcNow + RetryAfterFailure);
                    break;
            }

            await context.SaveChangesAsync(ct);
            return 0;
        }, ct);
        return answer.Outcome == GitHubOutcome.Done;
    }

    private async Task<T> InScopeAsync<T>(Func<Task<T>> work, CancellationToken ct)
    {
        context.ChangeTracker.Clear();
        using var system = new SystemContextScope(tenant, logger, "repository-issue-push", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await rls.ApplyAsync(ct);
        var result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }
}

internal sealed class RepositoryIssuePushService(
    IServiceScopeFactory scopeFactory, ILogger<RepositoryIssuePushService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                await scope.ServiceProvider.GetRequiredService<RepositoryIssuePushSweeper>().RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError(ex, "Repository issue push pass failed"); }

            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
