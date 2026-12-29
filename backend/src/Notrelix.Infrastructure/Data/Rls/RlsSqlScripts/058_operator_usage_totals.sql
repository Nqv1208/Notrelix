-- =============================================================================
-- 058_operator_usage_totals.sql — The platform operator sees how much the product is used, across tenants
-- =============================================================================
-- The operator login keeps no privilege on the analytics tables. One owner-defined function answers with one row per
-- completed week and metric: the total and the number of tenants (accounts) behind it.
--
-- A week and metric with fewer than 5 contributing tenants returns no row. So that a hidden bucket cannot be worked out,
-- the function takes no argument (no date range or filter to subtract one answer from another), covers completed Monday
-- weeks (UTC) only, and returns no total across weeks or metrics.
-- =============================================================================

DO $$
BEGIN
    IF ops.table_exists('analytics', 'workspace_usage_daily') AND EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'operators') THEN
        EXECUTE $fn$
            CREATE OR REPLACE FUNCTION operators.usage_weekly()
            RETURNS TABLE (week_start date, metric text, tenants integer, total bigint)
            LANGUAGE sql
            STABLE
            SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp
            AS $body$
                WITH this_week AS (
                    SELECT date_trunc('week', now() AT TIME ZONE 'UTC')::date AS monday
                ),
                per_tenant AS (
                    SELECT date_trunc('week', u.usage_date::timestamp)::date AS week_start, m.metric, w.account_id, sum(m.amount) AS amount
                      FROM analytics.workspace_usage_daily u
                      JOIN workspace.workspaces w ON w.id = u.workspace_id
                     CROSS JOIN this_week t
                     CROSS JOIN LATERAL (VALUES
                            ('new_members', u.new_users),
                            ('boards_created', u.boards_created),
                            ('items_created', u.items_created),
                            ('pages_created', u.docs_created),
                            ('comments_created', u.comments_created),
                            ('attachments_added', u.attachment_count)) AS m(metric, amount)
                     WHERE u.usage_date >= t.monday - 7 * 26 AND u.usage_date < t.monday AND m.amount > 0
                     GROUP BY 1, 2, 3
                )
                SELECT p.week_start, p.metric, count(*)::integer, sum(p.amount)::bigint
                  FROM per_tenant p
                 GROUP BY p.week_start, p.metric
                HAVING count(*) >= 5
                 ORDER BY p.week_start DESC, p.metric
            $body$
        $fn$;

        REVOKE ALL ON FUNCTION operators.usage_weekly() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION operators.usage_weekly() TO notrelix_operator;
    END IF;
END $$;
