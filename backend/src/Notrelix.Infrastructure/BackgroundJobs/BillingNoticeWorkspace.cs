using Notrelix.Infrastructure.Data;

namespace Notrelix.Infrastructure.BackgroundJobs;

/// <summary>
/// The workspace an account's billing notices go through: one an account Owner is a member of (so the link in the notice opens
/// for them), among those the one whose person last went to the provider's pages, else the account's first workspace. The
/// account Owners and that workspace's delegates are told.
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
                 ORDER BY EXISTS (
                       SELECT 1 FROM workspace.workspace_members wm
                         JOIN account.account_members am ON am.account_id = wm.account_id AND am.user_id = wm.user_id
                        WHERE wm.workspace_id = w.id AND wm.status = 'Active'
                          AND am.role = 'Owner' AND am.status = 'Active' AND am.deleted_at IS NULL) DESC,
                     v.last_visit DESC NULLS LAST, w.created_at, w.id
                 LIMIT 1
                """)
            .FirstOrDefaultAsync(cancellationToken);
}
