-- =============================================================================
-- 047_operator_dead_letters.sql — The platform operator inspects and settles dead-lettered outbox messages
-- =============================================================================
-- A dead letter is an outbox row with status 'Failed' and an exhausted retry budget (retry_count >= max_retries); no
-- dispatcher claims it again. The operator console lists such rows and either requeues one (a fresh retry budget, the same
-- event id, so a consumer's dedup key still holds and the effect happens once) or discards it with a reason.
--
-- The operator login keeps no privilege on messaging.outbox_messages beyond the INSERT of 027. Two owner-defined functions
-- are the whole door, and each is bounded by what it returns and what it writes:
--
--   operators.dead_letters      metadata of dead-letter rows (or of the one named by p_id), oldest first, at most p_take rows. No payload, header or metadata
--                               column is returned, so the operator inspects a dead letter without reading tenant content.
--   operators.settle_dead_letter  one conditional UPDATE of one row, and only while it is still a dead letter: 'requeue' leaves
--                               it Pending with a fresh budget, 'discard' leaves it Processed with the error code
--                               OperatorDiscarded (the row stays as evidence and an ordered stream it blocked is released).
--                               Answers 1 when it changed the row and 0 when it did not (not a dead letter, or already settled).
-- =============================================================================

DO $$
BEGIN
    IF ops.table_exists('messaging', 'outbox_messages') AND EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'operators') THEN
        EXECUTE $fn$
            CREATE OR REPLACE FUNCTION operators.dead_letters(p_take integer, p_id uuid DEFAULT NULL)
            RETURNS TABLE (
                id uuid, event_id uuid, account_id uuid, workspace_id uuid, message_name varchar, source_context varchar,
                retry_count integer, max_retries integer, last_error_code varchar, error_message text,
                created_at timestamptz, updated_at timestamptz)
            LANGUAGE sql
            STABLE
            SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp
            AS $body$
                SELECT m.id, m.event_id, m.account_id, m.workspace_id, m.message_name, m.source_context,
                       m.retry_count, m.max_retries, m.last_error_code, m.error_message, m.created_at, m.updated_at
                  FROM messaging.outbox_messages m
                 WHERE m.status = 'Failed' AND m.retry_count >= m.max_retries AND (p_id IS NULL OR m.id = p_id)
                 ORDER BY m.created_at, m.id
                 LIMIT least(greatest(p_take, 1), 100)
            $body$
        $fn$;

        EXECUTE $fn$
            CREATE OR REPLACE FUNCTION operators.settle_dead_letter(p_id uuid, p_action text, p_now timestamptz)
            RETURNS integer
            LANGUAGE plpgsql
            SECURITY DEFINER
            SET search_path = pg_catalog, pg_temp
            AS $body$
            DECLARE
                v_changed integer;
            BEGIN
                IF p_action = 'requeue' THEN
                    UPDATE messaging.outbox_messages
                       SET status = 'Pending', retry_count = 0, next_attempt_at = p_now,
                           last_error_code = NULL, error_message = NULL, updated_at = p_now
                     WHERE id = p_id AND status = 'Failed' AND retry_count >= max_retries;
                ELSIF p_action = 'discard' THEN
                    UPDATE messaging.outbox_messages
                       SET status = 'Processed', processed_at = p_now, last_error_code = 'OperatorDiscarded', updated_at = p_now
                     WHERE id = p_id AND status = 'Failed' AND retry_count >= max_retries;
                ELSE
                    RAISE EXCEPTION 'unknown dead-letter action %', p_action USING ERRCODE = '22023';
                END IF;
                GET DIAGNOSTICS v_changed = ROW_COUNT;
                RETURN v_changed;
            END
            $body$
        $fn$;

        REVOKE ALL ON FUNCTION operators.dead_letters(integer, uuid) FROM PUBLIC;
        REVOKE ALL ON FUNCTION operators.settle_dead_letter(uuid, text, timestamptz) FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION operators.dead_letters(integer, uuid) TO notrelix_operator;
        GRANT EXECUTE ON FUNCTION operators.settle_dead_letter(uuid, text, timestamptz) TO notrelix_operator;
    END IF;
END $$;
