-- =============================================================================
-- 064_repository_links.sql — linked provider repositories and their signed webhook
-- =============================================================================
SELECT ops.apply_scoped_business_policies('integration', 'repository_links', true);

-- 020 takes the support login off every tenant table; the helper above brings it back, so it goes again here.
DO $$
BEGIN
    IF ops.table_exists('integration', 'repository_links') THEN
        DROP POLICY IF EXISTS p_support_select ON integration.repository_links;
    END IF;
END $$;

-- A repository delivery was verified by signature. The database derives its tenant from the webhook path of a live
-- link whose connection is usable, and enters the same bounded scope as a calendar callback (017): it can only claim
-- the receipt and enqueue the processing message of that account and workspace.
CREATE OR REPLACE FUNCTION ops.enter_repository_webhook_scope(p_webhook_path text)
RETURNS TABLE (account_id uuid, workspace_id uuid, repository_id uuid, connection_id uuid)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v_link record;
BEGIN
    SELECT l.id, l.account_id, l.workspace_id, l.connection_id INTO v_link
      FROM integration.repository_links l
      JOIN integration.integration_connections c
        ON c.id = l.connection_id AND c.workspace_id = l.workspace_id AND c.account_id = l.account_id
     WHERE l.webhook_path = p_webhook_path
       AND l.deleted_at IS NULL
       AND c.deleted_at IS NULL
       AND c.status IN ('Active', 'Error');

    IF v_link.id IS NULL THEN
        RETURN;
    END IF;

    PERFORM set_config('app.request_scope', 'token', true);
    PERFORM set_config('app.scope_token_purpose', 'calendar-webhook', true);
    PERFORM set_config('app.scope_token_hash', '', true);
    PERFORM set_config('app.scope_account_id', v_link.account_id::text, true);
    PERFORM set_config('app.scope_workspace_id', v_link.workspace_id::text, true);
    PERFORM set_config('app.scope_user_id', '', true);
    PERFORM set_config('app.scope_invitee_id', '', true);
    PERFORM set_config('app.current_user_id', '', true);
    PERFORM set_config('app.current_account_id', v_link.account_id::text, true);
    PERFORM set_config('app.current_workspace_id', v_link.workspace_id::text, true);

    RETURN QUERY SELECT v_link.account_id, v_link.workspace_id, v_link.id, v_link.connection_id;
END;
$$;

REVOKE ALL ON FUNCTION ops.enter_repository_webhook_scope(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.enter_repository_webhook_scope(text) TO notrelix_app;
