-- =============================================================================
-- 037_public_page_scope.sql — The per-page principal of an anonymous public page link
-- =============================================================================
-- A visitor of a public page link has no user, no session and no workspace. The request enters a scope bound
-- to exactly ONE page: the database derives the page (and its account and workspace) from the SHA-256 digest of
-- the link token, and only while the link is currently open to the public: an Active share link of access
-- mode Public, for a documents page, not expired; the page live and not in the trash; its workspace active and
-- not deleted with the workspace's public-links switch on; and its Account neither suspended nor closed.
-- Anything else enters nothing, so a wrong, revoked, expired, switched-off or trashed link is
-- indistinguishable from an unknown token (404). Revoking the link, turning the switch off or trashing the
-- page ends the principal at once; turning the switch on again revives only links that were not revoked.
--
-- What the scope can do, and nothing more: READ the one page and its blocks. It has no insert, update or
-- delete, reads no other page, comment, member or workspace row, and is a token-kind scope (never a member of
-- ops.is_worker_scope()) with the purpose 'public-page', ending with the transaction.
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.has_public_page_scope(p_account uuid, p_workspace uuid, p_page uuid)
RETURNS boolean
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
    SELECT p_page IS NOT NULL
       AND p_account IS NOT NULL
       AND p_workspace IS NOT NULL
       AND ops.current_request_scope() = 'token'
       AND ops.current_setting_text('app.scope_token_purpose') = 'public-page'
       AND p_account = ops.current_setting_uuid('app.scope_account_id')
       AND p_workspace = ops.current_setting_uuid('app.scope_workspace_id')
       AND p_page = ops.current_setting_uuid('app.scope_page_id');
$$;

-- Enters the public-page scope for the link with this token digest. Returns the derived page, account and
-- workspace, or nothing (no scope entered) when no link is open to the public under the digest.
-- Must run inside a transaction: the values are transaction-local.
CREATE OR REPLACE FUNCTION ops.enter_public_page_scope(p_token_hash text)
RETURNS TABLE (page_id uuid, account_id uuid, workspace_id uuid)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v_page uuid;
    v_account uuid;
    v_workspace uuid;
BEGIN
    -- A SHA-256 digest in base64 is exactly 44 characters; anything else cannot be a link.
    IF p_token_hash IS NULL OR length(p_token_hash) <> 44 THEN
        RETURN;
    END IF;

    SELECT l.resource_id, l.account_id, l.workspace_id
      INTO v_page, v_account, v_workspace
      FROM governance.share_links l
      JOIN docs.pages p ON p.id = l.resource_id AND p.account_id = l.account_id AND p.workspace_id = l.workspace_id
                       AND p.deleted_at IS NULL AND p.status = 'Active'
      JOIN workspace.workspaces w ON w.id = l.workspace_id AND w.account_id = l.account_id
                                 AND w.deleted_at IS NULL AND w.status = 'Active'
                                 AND w.settings_allow_public_sharing
      JOIN account.accounts a ON a.id = l.account_id AND a.status NOT IN ('Suspended', 'Closed')
     WHERE l.token_hash = p_token_hash
       AND l.resource_type = 'documents.page'
       AND l.access_mode = 'Public'
       AND l.status = 'Active'
       AND l.expires_at IS NOT NULL
       AND l.expires_at > now();

    IF v_page IS NULL THEN
        RETURN;
    END IF;

    PERFORM set_config('app.request_scope', 'token', true);
    PERFORM set_config('app.scope_token_purpose', 'public-page', true);
    PERFORM set_config('app.scope_token_hash', '', true);
    PERFORM set_config('app.scope_account_id', v_account::text, true);
    PERFORM set_config('app.scope_workspace_id', v_workspace::text, true);
    PERFORM set_config('app.scope_page_id', v_page::text, true);
    PERFORM set_config('app.scope_user_id', '', true);
    PERFORM set_config('app.scope_invitee_id', '', true);
    PERFORM set_config('app.current_user_id', '', true);
    PERFORM set_config('app.current_account_id', v_account::text, true);
    PERFORM set_config('app.current_workspace_id', v_workspace::text, true);

    RETURN QUERY SELECT v_page, v_account, v_workspace;
END;
$$;

REVOKE ALL ON FUNCTION ops.has_public_page_scope(uuid, uuid, uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.enter_public_page_scope(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.has_public_page_scope(uuid, uuid, uuid) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.enter_public_page_scope(text) TO notrelix_app;

-- Read: the one page and its blocks.
SELECT ops.create_policy(
    'docs', 'pages', 'p_app_select_public_page_scope', 'SELECT', 'notrelix_app',
    'ops.has_public_page_scope(account_id, workspace_id, id)', NULL);
SELECT ops.create_policy(
    'docs', 'blocks', 'p_app_select_public_page_scope', 'SELECT', 'notrelix_app',
    'ops.has_public_page_scope(account_id, workspace_id, page_id)', NULL);
