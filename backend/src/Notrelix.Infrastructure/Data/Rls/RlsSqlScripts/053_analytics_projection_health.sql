-- =============================================================================
-- 053_analytics_projection_health.sql — The platform operator sees whether the Analytics projections are current
-- =============================================================================
-- analytics.projection_checks holds the last reconcile pass of each projection: counts and times, no tenant column. The worker
-- login owns it; no other tenant login has a policy on it.
--
-- The operator login keeps no privilege on messaging, reporting or analytics tables. Two owner-defined functions answer with
-- counts and times only, never a workspace, an event id or a payload:
--
--   operators.projection_facts   one row per fact kind of a projection: facts stored since p_since that the projection's
--                                consumer has not applied, split by where they stopped. A fact is applied when the consumer's
--                                dedup row exists, because that row commits together with the projection's own rows. Facts a
--                                reconcile pass has proven to be in the projection (verified_through) are not searched.
--   operators.projection_checks  the last reconcile pass of each projection.
-- =============================================================================

SELECT ops.apply_worker_internal_policies('analytics', 'projection_checks', false);

DO $$
BEGIN
    IF ops.table_exists('analytics', 'projection_checks') THEN
        -- 020 takes the support policy off every internal table; the helper above brings it back, so it goes again here.
        DROP POLICY IF EXISTS p_support_select ON analytics.projection_checks;
    END IF;

    IF ops.table_exists('analytics', 'projection_checks') AND EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'operators') THEN
        EXECUTE $fn$
            CREATE OR REPLACE FUNCTION operators.projection_facts(
                p_projections text[], p_messages text[], p_versions integer[], p_consumers text[], p_contexts text[], p_since timestamptz)
            RETURNS TABLE (
                projection text, message_name text, waiting integer, dead_lettered integer, not_applied integer, discarded integer,
                oldest_at timestamptz, last_applied_at timestamptz)
            LANGUAGE sql
            STABLE
            SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp
            AS $body$
                SELECT f.projection, f.message_name, o.waiting, o.dead_lettered, o.not_applied, o.discarded, o.oldest_at,
                       (SELECT p.processed_at
                          FROM messaging.processed_events p
                         WHERE p.consumer_name = f.consumer_name AND p.status = 'Succeeded'
                         ORDER BY p.claimed_at DESC
                         LIMIT 1)
                  FROM unnest(p_projections, p_messages, p_versions, p_consumers) AS f(projection, message_name, version, consumer_name)
                  LEFT JOIN analytics.projection_checks c ON c.projection_name = f.projection
                 CROSS JOIN LATERAL (
                    SELECT count(*) FILTER (WHERE m.status <> 'Processed' AND NOT (m.status = 'Failed' AND m.retry_count >= m.max_retries))::integer AS waiting,
                           count(*) FILTER (WHERE m.status = 'Failed' AND m.retry_count >= m.max_retries)::integer AS dead_lettered,
                           count(*) FILTER (WHERE m.status = 'Processed' AND m.last_error_code IS DISTINCT FROM 'OperatorDiscarded')::integer AS not_applied,
                           count(*) FILTER (WHERE m.status = 'Processed' AND m.last_error_code = 'OperatorDiscarded')::integer AS discarded,
                           min(m.created_at) FILTER (WHERE m.status <> 'Processed' OR m.last_error_code IS DISTINCT FROM 'OperatorDiscarded') AS oldest_at
                      FROM messaging.outbox_messages m
                     WHERE m.source_context = ANY (p_contexts)
                       AND m.message_name = f.message_name
                       AND m.schema_version = f.version
                       AND m.created_at >= greatest(p_since, c.verified_through)
                       AND NOT EXISTS (
                            SELECT 1 FROM messaging.processed_events p
                             WHERE p.event_id = m.event_id AND p.consumer_name = f.consumer_name AND p.status = 'Succeeded')
                 ) o
            $body$
        $fn$;

        EXECUTE $fn$
            CREATE OR REPLACE FUNCTION operators.projection_checks()
            RETURNS TABLE (
                projection text, checked_at timestamptz, workspaces integer, drifted integer, missing_rows integer,
                extra_rows integer, stale_rows integer, failed integer, repaired integer)
            LANGUAGE sql
            STABLE
            SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp
            AS $body$
                SELECT c.projection_name, c.checked_at, c.workspaces, c.drifted, c.missing_rows, c.extra_rows, c.stale_rows, c.failed, c.repaired
                  FROM analytics.projection_checks c
            $body$
        $fn$;

        REVOKE ALL ON FUNCTION operators.projection_facts(text[], text[], integer[], text[], text[], timestamptz) FROM PUBLIC;
        REVOKE ALL ON FUNCTION operators.projection_checks() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION operators.projection_facts(text[], text[], integer[], text[], text[], timestamptz) TO notrelix_operator;
        GRANT EXECUTE ON FUNCTION operators.projection_checks() TO notrelix_operator;
    END IF;
END $$;
