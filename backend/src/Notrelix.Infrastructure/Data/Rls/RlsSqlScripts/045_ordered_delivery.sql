-- =============================================================================
-- 045_ordered_delivery.sql — Ordered consumer delivery: stream counter, consumer cursors, parked events
-- =============================================================================
-- Three background tables, none readable or writable by the application login directly:
--   messaging.stream_sequences       last version handed out per stream (the aggregate id), written only by the function below
--   messaging.consumer_stream_cursors highest version a consumer endpoint applied per stream, written by the worker
--   messaging.parked_events          events that arrived before their predecessor, parked or dead-lettered, written by the worker
-- The worker login owns them (p_worker_all), as it does messaging.processed_events. Support has no policy (020).
--
--   ops.next_stream_versions  reserves p_count contiguous versions of one stream and returns the last one. It takes the stream's
--                             counter row lock until the caller's transaction ends, so concurrent writers of one aggregate take
--                             versions in commit order and a rolled-back save returns its versions. The caller must hold access
--                             to the workspace (worker: always), and a stream belongs to one workspace for good.
-- =============================================================================

SELECT ops.apply_worker_internal_policies('messaging', 'stream_sequences', false);
SELECT ops.apply_worker_internal_policies('messaging', 'consumer_stream_cursors', false);
SELECT ops.apply_worker_internal_policies('messaging', 'parked_events', false);

DO $$
DECLARE
    t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['stream_sequences', 'consumer_stream_cursors', 'parked_events']
    LOOP
        IF ops.table_exists('messaging', t) THEN
            -- 020 takes the support policy off every tenant table; the helper above brings it back, so it goes again here.
            EXECUTE format('DROP POLICY IF EXISTS p_support_select ON messaging.%I', t);
        END IF;
    END LOOP;
END $$;

CREATE OR REPLACE FUNCTION ops.next_stream_versions(
    p_stream text,
    p_account uuid,
    p_workspace uuid,
    p_count integer)
RETURNS bigint
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, messaging, ops, pg_temp
AS $$
DECLARE
    v_last bigint;
BEGIN
    IF p_stream IS NULL OR length(p_stream) = 0 OR length(p_stream) > 320
       OR p_account IS NULL OR p_workspace IS NULL OR p_count IS NULL OR p_count < 1 THEN
        RAISE EXCEPTION 'A stream version reservation needs a stream, its account and workspace, and a count of at least 1' USING ERRCODE = '22023';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Stream version access denied for the current scope' USING ERRCODE = '42501';
    END IF;

    INSERT INTO messaging.stream_sequences AS s (stream_key, account_id, workspace_id, last_version, updated_at)
    VALUES (p_stream, p_account, p_workspace, p_count, now())
    ON CONFLICT (stream_key) DO UPDATE
    SET last_version = s.last_version + p_count, updated_at = now()
    WHERE s.workspace_id = p_workspace
    RETURNING s.last_version INTO v_last;

    IF v_last IS NULL THEN
        -- The stream exists and belongs to another workspace: refused with the same answer as no access.
        RAISE EXCEPTION 'Stream version access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    RETURN v_last;
END;
$$;

REVOKE ALL ON FUNCTION ops.next_stream_versions(text, uuid, uuid, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.next_stream_versions(text, uuid, uuid, integer) TO notrelix_app, notrelix_worker;
