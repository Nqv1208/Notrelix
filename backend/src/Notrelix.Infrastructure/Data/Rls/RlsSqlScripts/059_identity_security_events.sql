-- =============================================================================
-- 059_identity_security_events.sql — Identity security changes: written by the person, read by the platform operator
-- =============================================================================
-- One row in audit.security_events per password, MFA, session or provider change, inserted in the transaction of the
-- change. The row belongs to the person: no workspace (the table has no account column), so no tenant login selects it.
--
--   p_app_insert_identity_self  the application login inserts a row about the user of its own scope and nothing else.
--   operators.identity_security_events  the operator login keeps no privilege on the table; this owner-defined function
--                               returns identity rows only, at most 100 a call, newest first.
-- =============================================================================

DO $$
BEGIN
    IF ops.table_exists('audit', 'security_events') THEN
        PERFORM ops.create_policy('audit', 'security_events', 'p_app_insert_identity_self', 'INSERT', 'notrelix_app', NULL,
            'user_id = ops.current_user_id() AND workspace_id IS NULL AND event_type LIKE ''Identity.%''');
    END IF;

    IF ops.table_exists('audit', 'security_events') AND EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'operators') THEN
        EXECUTE $fn$
            CREATE OR REPLACE FUNCTION operators.identity_security_events(
                p_user uuid, p_event_type text, p_before timestamptz, p_before_id uuid, p_take integer)
            RETURNS TABLE (
                id uuid, user_id uuid, actor_user_id uuid, event_type text, outcome text, occurred_at timestamptz,
                ip_address text, user_agent text, session_id uuid)
            LANGUAGE sql
            STABLE
            SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp
            AS $body$
                SELECT e.id, e.user_id, (e.metadata_json ->> 'actorUserId')::uuid, e.event_type::text, e.outcome::text,
                       e.occurred_at, e.ip_address::text, e.user_agent::text, e.session_id
                  FROM audit.security_events e
                 WHERE e.event_type LIKE 'Identity.%' AND e.workspace_id IS NULL
                   AND (p_user IS NULL OR e.user_id = p_user)
                   AND (p_event_type IS NULL OR e.event_type = p_event_type)
                   AND (p_before IS NULL OR e.occurred_at < p_before
                        OR (e.occurred_at = p_before AND e.id < p_before_id))
                 ORDER BY e.occurred_at DESC, e.id DESC
                 LIMIT least(greatest(p_take, 1), 100)
            $body$
        $fn$;

        REVOKE ALL ON FUNCTION operators.identity_security_events(uuid, text, timestamptz, uuid, integer) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION operators.identity_security_events(uuid, text, timestamptz, uuid, integer) TO notrelix_operator;
    END IF;
END $$;
