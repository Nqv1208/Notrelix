using Notrelix.Application.Common.SystemOperations;
using Notrelix.Application.Features.Automation.Executions.Services;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// One pass over the provider runs that stopped between the send and its outcome (UC-INT-F07): the process ended during the
/// call, and a redelivery that came while the claim was still fresh was dropped, so nothing else would settle them. A run that
/// is in progress for longer than the claim may be fresh gets the outcome on record, or ends as an unknown one. Nothing is sent.
/// </summary>
internal sealed class AutomationDispatchReconciler(
    ApplicationDbContext context,
    ICurrentTenantContext tenant,
    IRlsSessionContext rls,
    N8nDispatchUseCase dispatch,
    IDateTimeProvider clock,
    IOptions<N8nOptions> options,
    ILogger<AutomationDispatchReconciler> logger)
{
    internal const int BatchSize = 100;

    private static readonly SystemOperationReason Reason =
        new("Automation", "Settle the provider runs that stopped before their outcome was kept");

    /// <returns>The number of runs settled in this pass.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        using var system = new SystemContextScope(tenant, logger, "automation-dispatch.reconcile", Reason);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await rls.ApplyAsync(cancellationToken);

        var before = clock.UtcNow - TimeSpan.FromSeconds(options.Value.ProviderEffectClaimStaleAfterSeconds);
        var settled = 0;
        var read = 0;
        List<AutomationExecution> stale;
        do
        {
            stale = await context.AutomationExecutions
                .Where(e => e.Status == AutomationExecutionStatus.Running && e.StartedAt < before)
                .OrderBy(e => e.StartedAt).ThenBy(e => e.Id)
                .Skip(read)
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            read += stale.Count;

            foreach (var execution in stale)
            {
                // Only a provider call can have an outcome this side does not know. Other runs stay as they are, so the pass
                // reads on past them; otherwise a full batch of them would hide every provider run behind it.
                if (!AutomationActionKinds.IsIntegration(AutomationRuleSnapshot.TryDeserialize(execution.ConfigurationSnapshot)?.Actions[0].Type))
                    continue;
                await dispatch.ReconcileInterruptedAsync(execution, cancellationToken);
                settled++;
            }
        } while (stale.Count == BatchSize && settled < BatchSize);

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (settled > 0) logger.LogWarning("Settled {Count} automation runs whose provider call was interrupted", settled);
        return settled;
    }
}

/// <summary>Hosted loop of <see cref="AutomationDispatchReconciler"/>; each pass runs in its own worker DI scope.</summary>
internal sealed class AutomationDispatchReconciliationService(
    IServiceScopeFactory scopeFactory, ILogger<AutomationDispatchReconciliationService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateWorkerAsyncScope();
                await scope.ServiceProvider.GetRequiredService<AutomationDispatchReconciler>().RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Automation dispatch reconciliation pass failed");
            }
        }
    }
}
