using Notrelix.Application.Features.Collaboration.Public.Purge;
using System.Text.Json;
using Notrelix.Application.Common.SystemOperations;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Audit;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// Purge of the Documents trash (UC-DCT-A17, owner decision 3: "Pages and comments: trash 30 days, then purge").
/// A page trashed more than <see cref="DeletedPagePurgeOptions.Window"/> ago, or deleted that long ago, is removed for
/// good with the rows that follow it, and one audit fact (<c>PurgePage</c>) is written. Bound from
/// <c>Documents:Pages:Purge</c> and validated on start. Off by default, like the board purge: removing a page is
/// irreversible, so an operator turns it on. See <c>backend/docs/operations/configuration-and-runtime.md</c>.
/// </summary>
public sealed class DeletedPagePurgeOptions
{
    public const string SectionName = "Documents:Pages:Purge";

    /// <summary>When false nothing is purged. Default false.</summary>
    public bool Enabled { get; init; }

    /// <summary>How long a trashed or deleted page stays recoverable. Default 30 days (owner decision 3).</summary>
    public TimeSpan Window { get; init; } = TimeSpan.FromDays(30);

    /// <summary>Time between passes. Default 1 hour.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Maximum pages purged per pass (each in its own transaction). Default 50.</summary>
    public int BatchSize { get; init; } = 50;
}

public sealed class DeletedPagePurgeOptionsValidator : IValidateOptions<DeletedPagePurgeOptions>
{
    public static readonly TimeSpan MinWindow = TimeSpan.FromDays(1);
    public static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromDays(1);
    public const int MaxBatchSize = 1_000;

    public ValidateOptionsResult Validate(string? name, DeletedPagePurgeOptions options)
    {
        var failures = new List<string>();
        var section = DeletedPagePurgeOptions.SectionName;

        if (options.Window < MinWindow)
            failures.Add($"{section}:Window must be at least {MinWindow}.");
        if (options.Interval < MinInterval || options.Interval > MaxInterval)
            failures.Add($"{section}:Interval must be between {MinInterval} and {MaxInterval}.");
        if (options.BatchSize is < 1 or > MaxBatchSize)
            failures.Add($"{section}:BatchSize must be between 1 and {MaxBatchSize}.");

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// One purge pass, built like <see cref="DeletedBoardPurger"/>. Each expired page is purged in its own transaction
/// under the system (worker) tenant with the RLS worker scope: the page row is claimed with
/// <c>FOR UPDATE SKIP LOCKED</c>, so two instances never purge one page twice and a restore racing the purge waits,
/// then finds NotFound. In the same transaction it removes every <c>docs</c> row naming the page in a uuid
/// <c>page_id</c> or <c>*_page_id</c> column (blocks, versions, snapshots, ...), every row whose foreign key into
/// one of those follows it, then the page row, children before parents by the live foreign keys.
/// </summary>
/// <remarks>
/// A trashed page's trash time is its <c>updated_at</c>: the whole subtree gets the same time when it goes to the
/// trash and a trashed page cannot be edited. A page is claimed only once no page names it as parent, so a subtree
/// goes leaves first, one page per transaction. The page's comments, attachments, watchers and read states go through
/// <see cref="ICollaborationTargetPurge"/> in the same transaction (L25, UC-COL-F02). Kept: rows of other contexts that
/// name the page without a foreign key (activity in Collaboration, search projections, UC-DCT-L05), and the audit trail.
/// </remarks>
internal sealed class DeletedPagePurger
{
    private const string PagesTable = "docs.pages";
    private const string PageKind = "documents.page";

    private static readonly SystemOperationReason PurgeReason =
        new("Documents", "Purge the pages trashed or deleted more than 30 days ago");

    private readonly ApplicationDbContext _context;
    private readonly ICollaborationTargetPurge _collaboration;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly IDateTimeProvider _clock;
    private readonly DeletedPagePurgeOptions _options;
    private readonly ILogger<DeletedPagePurger> _logger;
    private IReadOnlyList<DeletedBoardPurger.PurgeStep>? _plan;

    public DeletedPagePurger(
        ApplicationDbContext context,
        ICollaborationTargetPurge collaboration,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        IDateTimeProvider clock,
        IOptions<DeletedPagePurgeOptions> options,
        ILogger<DeletedPagePurger> logger)
    {
        _context = context;
        _collaboration = collaboration;
        _tenant = tenant;
        _rls = rls;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    /// <returns>The number of pages purged.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        // Strictly older than the window: a page is recoverable up to and including its last instant.
        var cutoff = _clock.UtcNow - _options.Window;
        var count = 0;
        while (count < _options.BatchSize && !cancellationToken.IsCancellationRequested)
        {
            if (!await PurgeOneAsync(cutoff, cancellationToken))
                break;
            count++;
        }

        if (count > 0)
            _logger.LogInformation("Documents trash purge removed {Count} pages", count);
        return count;
    }

    private async Task<bool> PurgeOneAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(_tenant, _logger, "deleted-page.purge", PurgeReason);
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);

        var claimed = (await _context.Database.SqlQuery<PurgeTarget>($"""
            SELECT p.id, p.account_id, p.workspace_id, p.status, p.updated_at, p.deleted_at
            FROM docs.pages p
            WHERE ((p.deleted_at IS NOT NULL AND p.deleted_at < {cutoff})
                   OR (p.deleted_at IS NULL AND p.status = 'Archived' AND p.updated_at < {cutoff}))
              AND NOT EXISTS (SELECT 1 FROM docs.pages c WHERE c.parent_id = p.id)
            ORDER BY coalesce(p.deleted_at, p.updated_at)
            LIMIT 1
            FOR UPDATE OF p SKIP LOCKED
            """).ToListAsync(cancellationToken)).SingleOrDefault();

        if (claimed is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        // L25: the page's comments, attachments, watchers and read states go with it, in this transaction.
        var collaborationRows = await _collaboration.PurgeAsync(PageKind, [claimed.Id], _clock.UtcNow, cancellationToken);

        _plan ??= await ResolvePlanAsync(cancellationToken);
        long rows = 0;
        foreach (var step in _plan)
        {
#pragma warning disable EF1002 // identifiers come from the database catalog and are quoted; the page id is a parameter
            rows += await _context.Database.ExecuteSqlRawAsync(
                $"DELETE FROM {step.Table} WHERE {step.Predicate}",
                [new NpgsqlParameter("board", claimed.Id)],
                cancellationToken);
#pragma warning restore EF1002
        }

        await _context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM docs.pages WHERE id = {claimed.Id}", cancellationToken);

        var metadata = JsonSerializer.SerializeToDocument(new
        {
            accountId = claimed.AccountId,
            pageId = claimed.Id,
            trashedAt = claimed.DeletedAt is null ? claimed.UpdatedAt : (DateTimeOffset?)null,
            deletedAt = claimed.DeletedAt,
            tablesEmptied = _plan.Count,
            rowsRemoved = rows,
            collaborationRowsRemoved = collaborationRows,
        });
        _context.EnterpriseAuditLogs.Add(new AuditLog(
            claimed.WorkspaceId, null, "System", "PurgePage", "documents.page", claimed.Id, null, null,
            "Critical", "Succeeded", null, null, null, null, null, null, null, metadata, _clock.UtcNow));
        await _context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Purged page {Id}: {Rows} rows in {Tables} tables", claimed.Id, rows, _plan.Count);
        return true;
    }

    /// <summary>The <c>docs</c> tables (but pages) with a uuid <c>page_id</c> or <c>*_page_id</c> column, and the live foreign keys.</summary>
    private async Task<IReadOnlyList<DeletedBoardPurger.PurgeStep>> ResolvePlanAsync(CancellationToken cancellationToken)
    {
        var pageColumns = await _context.Database.SqlQuery<DeletedBoardPurger.TableColumn>($"""
            SELECT format('%I.%I', n.nspname, c.relname) AS table_name, format('%I', a.attname) AS column_name
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid AND c.relkind IN ('r', 'p')
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'docs' AND c.relname <> 'pages'
              AND (a.attname = 'page_id' OR a.attname LIKE '%\_page\_id')
              AND NOT a.attisdropped AND a.atttypid = 'uuid'::regtype
            """).ToListAsync(cancellationToken);
        var foreignKeys = await DeletedBoardPurger.ReadForeignKeysAsync(_context, cancellationToken);
        return DeletedBoardPurger.BuildPlan(pageColumns, foreignKeys, PagesTable);
    }

    private sealed record PurgeTarget(Guid Id, Guid AccountId, Guid WorkspaceId, string Status, DateTimeOffset UpdatedAt, DateTimeOffset? DeletedAt);
}

/// <summary>Hosted loop of <see cref="DeletedPagePurger"/>; each pass runs in its own DI scope.</summary>
internal sealed class DeletedPagePurgeService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly DeletedPagePurgeOptions _options;
    private readonly ILogger<DeletedPagePurgeService> _logger;

    public DeletedPagePurgeService(
        IServiceScopeFactory scopeFactory,
        IOptions<DeletedPagePurgeOptions> options,
        ILogger<DeletedPagePurgeService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("DeletedPagePurge is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                var purger = scope.ServiceProvider.GetRequiredService<DeletedPagePurger>();
                await purger.RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "DeletedPagePurge pass failed");
            }

            try
            {
                await Task.Delay(_options.Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
