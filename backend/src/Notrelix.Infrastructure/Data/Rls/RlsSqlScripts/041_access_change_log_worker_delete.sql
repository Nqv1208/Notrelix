-- =============================================================================
-- 041_access_change_log_worker_delete.sql — The Board access-change log is deleted by the worker only
-- =============================================================================
-- 007 gives the application login the scoped business policies of every workspace table, DELETE included.
-- A row of this log is append-only for a person: the retention sweep (the worker) is the only deleter, so the
-- application login loses its DELETE policy here. Its SELECT and INSERT policies stay as they are; the worker keeps
-- its ALL policy from 004. A DELETE by the application login then matches no row and removes nothing.
-- =============================================================================

DO $$
BEGIN
    IF ops.table_exists('governance', 'resource_access_changes') THEN
        DROP POLICY IF EXISTS p_app_delete ON governance.resource_access_changes;
    END IF;
END $$;
