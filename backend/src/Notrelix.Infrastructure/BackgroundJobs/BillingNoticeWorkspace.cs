using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// The workspace an account's billing notices go through: the one whose person last went to the provider's pages, else the
/// account's first workspace. Its billing managers are the ones told.
/// </summary>
internal static class BillingNoticeWorkspace
{
    public static Task<Guid?> FindAsync(ApplicationDbContext context, Guid accountId, CancellationToken cancellationToken) =>
        context.Database
            .SqlQuery<Guid?>($"""
                SELECT w.id AS "Value"
                  FROM workspace.workspaces w
                  LEFT JOIN LATERAL (
                       SELECT max(o.requested_at) AS last_visit FROM billing.billing_operations o
                        WHERE o.account_id = w.account_id AND o.origin_workspace_id = w.id) v ON true
                 WHERE w.account_id = {accountId} AND w.deleted_at IS NULL
                 ORDER BY v.last_visit DESC NULLS LAST, w.created_at, w.id
                 LIMIT 1
                """)
            .FirstOrDefaultAsync(cancellationToken);
}
