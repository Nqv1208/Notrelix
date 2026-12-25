using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Analytics.Placements.Services;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Analytics;
using Notrelix.Infrastructure.Messaging.Consumers.Analytics;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// The reconcile of the placement projection over all workspaces. Bound from <c>Analytics:Projections:Reconcile</c> and
/// validated on start. See <c>docs/operations/configuration-and-runtime.md</c>.
/// </summary>
public sealed class PlacementReconciliationOptions
{
    public const string SectionName = "Analytics:Projections:Reconcile";

    /// <summary>When false no pass runs and the operator sees the last one. Default true.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Time between passes. Default 24 hours.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(24);

    /// <summary>When true a workspace that differs is rebuilt in the same pass. Default false: a pass only reports.</summary>
    public bool Repair { get; init; }
}

public sealed class PlacementReconciliationOptionsValidator : IValidateOptions<PlacementReconciliationOptions>
{
    // A pass reads every item of every workspace, so it is never a tight loop.
    public static readonly TimeSpan MinInterval = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MaxInterval = TimeSpan.FromDays(7);

    public ValidateOptionsResult Validate(string? name, PlacementReconciliationOptions options) =>
        options.Interval >= MinInterval && options.Interval <= MaxInterval
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"{PlacementReconciliationOptions.SectionName}:Interval must be between {MinInterval} and {MaxInterval}.");
}

/// <summary>
/// One reconcile pass: compares the placement projection of each live workspace with the boards and stores the totals,
/// so the operator sees drift without seeing a tenant. It changes no projection row unless <c>Repair</c> is on.
///
/// <para>Tenant scope: the explicit system (worker) context, one workspace at a time, each in its own transaction, so one
/// workspace that fails neither stops the pass nor holds the others. Batch bound: workspace ids are read
/// <see cref="PageSize"/> at a time. Occurrence identity: none is needed, a pass is idempotent. Run record: one row in
/// <c>analytics.projection_checks</c> and one "pass finished" log entry.</para>
/// </summary>
internal sealed class PlacementReconciler
{
    internal const int PageSize = 200;

    private static readonly SystemOperationReason Reason =
        new("Analytics", "Compare the placement projection with the boards it counts");

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenantContext _tenant;
    private readonly IRlsSessionContext _rls;
    private readonly WorkspaceWorkItemPlacementService _placements;
    private readonly IDateTimeProvider _clock;
    private readonly PlacementReconciliationOptions _options;
    private readonly ILogger<PlacementReconciler> _logger;

    public PlacementReconciler(
        ApplicationDbContext context,
        ICurrentTenantContext tenant,
        IRlsSessionContext rls,
        WorkspaceWorkItemPlacementService placements,
        IDateTimeProvider clock,
        IOptions<PlacementReconciliationOptions> options,
        ILogger<PlacementReconciler> logger)
    {
        _context = context;
        _tenant = tenant;
        _rls = rls;
        _placements = placements;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Runs a pass when the last one is older than the interval, so a restart or a second worker does not repeat it. With
    /// repair on, drift the last pass only reported makes the next one due at once.
    /// </summary>
    public async Task<bool> RunIfDueAsync(CancellationToken cancellationToken)
    {
        using var system = OpenSystemScope();
        var last = await InTransactionAsync(
            () => _context.ProjectionChecks.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ProjectionName == AnalyticsProjection.Placements.Name, cancellationToken),
            cancellationToken);
        if (last is not null
            && _clock.UtcNow - last.CheckedAt < _options.Interval
            && !(_options.Repair && last.Drifted > last.Repaired))
            return false;

        await PassAsync(cancellationToken);
        return true;
    }

    public async Task<ProjectionPass> RunOnceAsync(CancellationToken cancellationToken)
    {
        using var system = OpenSystemScope();
        return await PassAsync(cancellationToken);
    }

    private SystemContextScope OpenSystemScope() => new(_tenant, _logger, "placement-reconcile.pass", Reason);

    private async Task<ProjectionPass> PassAsync(CancellationToken cancellationToken)
    {
        // Fixed for the whole pass: a fact stored before it is either in the boards that are read next or was applied.
        var settledBefore = _clock.UtcNow - PlacementComparison.SettleTime;
        var pass = ProjectionPass.Empty;

        for (Guid? after = null; ;)
        {
            var page = await NextWorkspacesAsync(after, cancellationToken);
            foreach (var workspaceId in page)
                pass = await CheckAsync(workspaceId, settledBefore, pass, cancellationToken);
            if (page.Count < PageSize)
                break;
            after = page[^1];
        }

        await InTransactionAsync(async () =>
        {
            var check = await _context.ProjectionChecks
                .FirstOrDefaultAsync(c => c.ProjectionName == AnalyticsProjection.Placements.Name, cancellationToken);
            if (check is null)
                _context.ProjectionChecks.Add(check = new ProjectionCheck(AnalyticsProjection.Placements.Name));
            check.Record(pass, settledBefore, _clock.UtcNow);
            return await _context.SaveChangesAsync(cancellationToken);
        }, cancellationToken);

        _logger.LogInformation(
            "Placement reconcile pass finished: {Workspaces} workspaces, {Drifted} drifted ({Missing} missing, {Extra} extra, {Stale} stale rows), {Repaired} repaired, {Failed} failed",
            pass.Workspaces, pass.Drifted, pass.Missing, pass.Extra, pass.Stale, pass.Repaired, pass.Failed);
        return pass;
    }

    private Task<List<Guid>> NextWorkspacesAsync(Guid? after, CancellationToken cancellationToken) =>
        InTransactionAsync(
            () => _context.Workspaces.AsNoTracking()
                .Where(w => after == null || w.Id > after)
                .OrderBy(w => w.Id)
                .Select(w => w.Id)
                .Take(PageSize)
                .ToListAsync(cancellationToken),
            cancellationToken);

    private async Task<ProjectionPass> CheckAsync(
        Guid workspaceId, DateTimeOffset settledBefore, ProjectionPass pass, CancellationToken cancellationToken)
    {
        try
        {
            var (found, repaired) = await InTransactionAsync(async () =>
            {
                var comparison = await _placements.CompareWorkspaceAsync(workspaceId, settledBefore, cancellationToken);
                if (comparison.Drift.Count == 0 || !_options.Repair)
                    return (comparison, false);

                await _placements.RebuildWorkspaceAsync(workspaceId, cancellationToken);
                await _context.SaveChangesAsync(cancellationToken);
                return (comparison, true);
            }, cancellationToken);

            if (found.Drift.Count > 0)
            {
                _logger.LogWarning(
                    "Placement projection of workspace {WorkspaceId} differs from its boards: {Missing} missing, {Extra} extra, {Stale} stale rows; repaired: {Repaired}",
                    workspaceId, found.Count(PlacementDriftKind.Missing), found.Count(PlacementDriftKind.Extra),
                    found.Count(PlacementDriftKind.Stale), repaired);
            }

            return pass with
            {
                Workspaces = pass.Workspaces + 1,
                Drifted = pass.Drifted + (found.Drift.Count > 0 ? 1 : 0),
                Missing = pass.Missing + found.Count(PlacementDriftKind.Missing),
                Extra = pass.Extra + found.Count(PlacementDriftKind.Extra),
                Stale = pass.Stale + found.Count(PlacementDriftKind.Stale),
                Repaired = pass.Repaired + (repaired ? 1 : 0),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Placement reconcile failed for workspace {WorkspaceId}", workspaceId);
            return pass with { Workspaces = pass.Workspaces + 1, Failed = pass.Failed + 1 };
        }
    }

    private async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        _context.ChangeTracker.Clear();
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _rls.ApplyAsync(cancellationToken);
        var result = await work();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}

/// <summary>Hosted loop of <see cref="PlacementReconciler"/>; each look runs in its own DI scope.</summary>
internal sealed class PlacementReconciliationService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PlacementReconciliationOptions _options;
    private readonly ILogger<PlacementReconciliationService> _logger;

    public PlacementReconciliationService(
        IServiceScopeFactory scopeFactory,
        IOptions<PlacementReconciliationOptions> options,
        ILogger<PlacementReconciliationService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("Placement reconcile is disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateWorkerAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PlacementReconciler>().RunIfDueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Placement reconcile pass failed");
            }

            try
            {
                await Task.Delay(PlacementReconciliationOptionsValidator.MinInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
