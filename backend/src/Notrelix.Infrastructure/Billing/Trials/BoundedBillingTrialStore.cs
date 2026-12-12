using Notrelix.Application.Features.Billing.Trials;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.Billing.Trials;

/// <summary>
/// Starts a trial through the owner-defined <c>ops.start_billing_trial</c> function (migration 043), on the application
/// connection. The call runs with the request's session context applied first, so the function sees the account and person of
/// the request and refuses any other. The application login has no write on subscriptions.
/// </summary>
internal sealed class BoundedBillingTrialStore(ApplicationDbContext context, IRlsSessionContext rls) : IBillingTrialStore
{
    private sealed record StoredRow(string Outcome, DateTimeOffset? TrialEndsAt);

    public async Task<BillingTrialStartResult> StartAsync(
        Guid accountId, Guid workspaceId, Guid userId, Guid planId, string planFamily, int trialDays, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        async Task<StoredRow> CallAsync(CancellationToken ct)
        {
            await rls.ApplyAsync(ct);
            return await context.Database
                .SqlQuery<StoredRow>($"""
                    SELECT outcome, trial_ends_at
                      FROM ops.start_billing_trial({accountId}, {workspaceId}, {userId}, {planId}, {planFamily}, {trialDays}, {at})
                    """)
                .SingleAsync(ct);
        }

        StoredRow row;
        if (context.Database.CurrentTransaction is not null)
        {
            row = await CallAsync(cancellationToken);
        }
        else
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            row = await CallAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new BillingTrialStartResult(Enum.Parse<BillingTrialStartOutcome>(row.Outcome), row.TrialEndsAt);
    }
}
