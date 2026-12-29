-- =============================================================================
-- 056_automation_health.sql — The platform operator sees whether Automation keeps up
-- =============================================================================
-- The operator login keeps no privilege on the automation tables. One owner-defined function answers with counts and times
-- only. What it can name is a run status, a failure class code, or a code its caller passed in for a stop reason. It never
-- returns the sentence stored on a rule or the error of a run. The caller chooses the patterns, though, so whoever holds
-- this login can test what a stop reason says; the login belongs to trusted code.
--
--   kind      code                                      oldest_at
--   Queued    null                                      when the oldest was created
--   Running   null                                      when the oldest started
--   Succeeded null (finished since p_since)             null
--   Failed    failure class (finished since p_since)    null
--   Stopped   the code of the first pattern that fits   null
-- =============================================================================

DO $$
BEGIN
    IF ops.table_exists('automation', 'automation_executions') AND EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'operators') THEN
        EXECUTE $fn$
            CREATE OR REPLACE FUNCTION operators.automation_health(p_since timestamptz, p_patterns text[], p_codes text[])
            RETURNS TABLE (kind text, code text, total integer, oldest_at timestamptz)
            LANGUAGE sql
            STABLE
            SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp
            AS $body$
                SELECT e.status::text, NULL::text, count(*)::integer,
                       min(CASE e.status WHEN 'Queued' THEN e.created_at ELSE e.started_at END)
                  FROM automation.automation_executions e
                 WHERE e.status IN ('Queued', 'Running')
                 GROUP BY e.status
                UNION ALL
                SELECT e.status::text, e.failure_class::text, count(*)::integer, NULL::timestamptz
                  FROM automation.automation_executions e
                 WHERE e.finished_at >= p_since AND e.status IN ('Succeeded', 'Failed')
                 GROUP BY e.status, e.failure_class
                UNION ALL
                SELECT 'Stopped', s.code, count(*)::integer, NULL::timestamptz
                  FROM automation.automation_rules r
                 CROSS JOIN LATERAL (
                    SELECT (SELECT p.code
                              FROM unnest(p_patterns, p_codes) WITH ORDINALITY AS p(pattern, code, place)
                             WHERE r.disabled_reason LIKE p.pattern
                             ORDER BY p.place
                             LIMIT 1) AS code
                 ) s
                 WHERE r.status = 'Disabled' AND r.disabled_reason IS NOT NULL AND r.deleted_at IS NULL
                 GROUP BY s.code
            $body$
        $fn$;

        REVOKE ALL ON FUNCTION operators.automation_health(timestamptz, text[], text[]) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION operators.automation_health(timestamptz, text[], text[]) TO notrelix_operator;
    END IF;
END $$;
