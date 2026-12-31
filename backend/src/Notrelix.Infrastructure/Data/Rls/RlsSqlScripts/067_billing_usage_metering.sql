-- =============================================================================
-- 067_billing_usage_metering.sql — Metered usage: the worker writes it, a tenant only reads totals
-- =============================================================================
-- A tenant request still appends capacity rows to the ledger (018), so it is kept from writing metered facts: rows with a
-- month (period_start) come from the worker only. The ledger is append-only for every login of the product.
--
--   ops.billing_usage_by_workspace  The account's workspaces with a metric's total of one month, their members and stored
--                                   bytes: one row per workspace the caller is an active member of, and one line with a
--                                   count for all the others, without names.
--                                   No row for a caller who does not hold the named workspace.
-- A database that is still being upgraded has no period_start column yet; until it does the policy is left out.
-- =============================================================================

DO $$
BEGIN
    IF ops.table_exists('billing', 'feature_usage_ledger') THEN
        EXECUTE 'REVOKE UPDATE, DELETE, TRUNCATE ON billing.feature_usage_ledger FROM notrelix_app, notrelix_auth, notrelix_worker';
    END IF;

    IF ops.column_exists('billing', 'feature_usage_ledger', 'period_start') THEN
        EXECUTE 'DROP POLICY IF EXISTS p_app_capacity_only ON billing.feature_usage_ledger';
        EXECUTE 'CREATE POLICY p_app_capacity_only ON billing.feature_usage_ledger AS RESTRICTIVE FOR INSERT '
             || 'TO notrelix_app, notrelix_auth WITH CHECK (period_start IS NULL)';
    END IF;
END $$;

CREATE OR REPLACE FUNCTION ops.billing_usage_by_workspace(p_account uuid, p_workspace uuid, p_metric text, p_period_start timestamptz)
RETURNS TABLE (workspace_id uuid, name text, workspace_count integer, used bigint, member_count integer, storage_bytes bigint)
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
#variable_conflict use_column
BEGIN
    IF p_account IS NULL OR NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RETURN;
    END IF;

    RETURN QUERY
    WITH runs AS (
        SELECT u.workspace_id, u.current_value::bigint AS used
          FROM billing.usage_metrics u
         WHERE u.account_id = p_account AND u.metric_key = p_metric AND u.period_start = p_period_start),
    -- A deleted workspace is listed only for what it ran this month, among the others.
    listed AS (
        SELECT w.id, w.name::text AS name,
               w.deleted_at IS NULL AND EXISTS (
                   SELECT 1 FROM workspace.workspace_members m
                    WHERE m.workspace_id = w.id AND m.user_id = ops.current_user_id() AND m.status = 'Active') AS mine,
               w.deleted_at IS NULL AS alive,
               COALESCE(r.used, 0) AS used
          FROM workspace.workspaces w
          LEFT JOIN runs r ON r.workspace_id = w.id
         WHERE w.account_id = p_account AND (w.deleted_at IS NULL OR r.used IS NOT NULL)),
    members AS (
        SELECT m.workspace_id, m.user_id
          FROM workspace.workspace_members m
          JOIN listed l ON l.id = m.workspace_id AND l.alive
         WHERE m.status = 'Active' AND m.role <> 'Guest'),
    files AS (
        SELECT a.workspace_id, SUM(a.file_size)::bigint AS bytes
          FROM collab.attachments a
         WHERE a.account_id = p_account AND a.storage_key IS NOT NULL AND a.purged_at IS NULL
         GROUP BY a.workspace_id)
    SELECT l.id, l.name, 1, l.used,
           (SELECT COUNT(*)::integer FROM members m WHERE m.workspace_id = l.id),
           COALESCE((SELECT f.bytes FROM files f WHERE f.workspace_id = l.id), 0)
      FROM listed l
     WHERE l.mine
    UNION ALL
    SELECT NULL::uuid, NULL::text, COUNT(*)::integer, COALESCE(SUM(o.used), 0)::bigint,
           (SELECT COUNT(DISTINCT m.user_id)::integer FROM members m JOIN listed x ON x.id = m.workspace_id AND NOT x.mine),
           COALESCE((SELECT SUM(f.bytes) FROM files f JOIN listed x ON x.id = f.workspace_id AND NOT x.mine), 0)::bigint
      FROM listed o
     WHERE NOT o.mine
    HAVING COUNT(*) > 0;
END;
$$;

REVOKE ALL ON FUNCTION ops.billing_usage_by_workspace(uuid, uuid, text, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.billing_usage_by_workspace(uuid, uuid, text, timestamptz) TO notrelix_app;
