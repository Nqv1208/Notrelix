-- =============================================================================
-- 060_member_mfa_reset.sql — A workspace Owner resets a member's second factor
-- =============================================================================
-- This is a door to ANOTHER person's factor: the application login can read and change only its own user's identity
-- rows. The function holds the whole rule itself and trusts nothing the handler says:
--   * app scope, the caller is ops.current_user_id() (never a parameter), the workspace is the request's own;
--   * the caller is an active Owner of that workspace;
--   * the member is someone else, active and not a Guest there, an active Owner of no workspace at all, active in no
--     other Account, and not an Owner of the Account; an Account administrator only when the caller is an Account Owner.
--     (An Account Admin can create a workspace, own it and add people: owning a workspace alone must not reach upwards.)
-- What it cannot check is the step-up proof (it lives outside the database): the handler spends it first.
-- It answers one boolean, and returns no secret and no identity row. Its audit row is written here, so the insert
-- policy of audit.security_events stays "about yourself only".
-- =============================================================================

-- Is this member out of reach because of what they own or administer, anywhere. The caller rule is that of 033: the Owner of the request's workspace
-- asking about an active member of it.
CREATE OR REPLACE FUNCTION ops.member_reset_protected(p_workspace uuid, p_user uuid)
RETURNS boolean
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, workspace, ops, pg_temp
AS $$
BEGIN
    IF p_workspace IS NULL OR p_user IS NULL
       OR ops.current_request_scope() <> 'app'
       OR ops.current_user_id() IS NULL
       OR p_workspace IS DISTINCT FROM ops.current_workspace_id()
       OR NOT EXISTS (
           SELECT 1 FROM workspace.workspace_members o
            WHERE o.workspace_id = p_workspace AND o.account_id = ops.current_account_id()
              AND o.user_id = ops.current_user_id() AND o.role = 'Owner' AND o.status = 'Active')
       OR NOT EXISTS (
           SELECT 1 FROM workspace.workspace_members t
            WHERE t.workspace_id = p_workspace AND t.account_id = ops.current_account_id()
              AND t.user_id = p_user AND t.status = 'Active') THEN
        RAISE EXCEPTION 'Membership lookup denied for the current scope' USING ERRCODE = '42501';
    END IF;

    RETURN EXISTS (
        SELECT 1 FROM workspace.workspace_members m
         WHERE m.user_id = p_user AND m.role = 'Owner' AND m.status = 'Active')
        OR EXISTS (
        SELECT 1 FROM account.account_members a
         WHERE a.user_id = p_user AND a.status IN ('Active', 'Suspended') AND a.deleted_at IS NULL
           AND (a.account_id <> ops.current_account_id()
                OR a.role = 'Owner'
                OR (a.role <> 'Member' AND NOT EXISTS (
                    SELECT 1 FROM account.account_members c
                     WHERE c.account_id = a.account_id AND c.user_id = ops.current_user_id()
                       AND c.role = 'Owner' AND c.status = 'Active' AND c.deleted_at IS NULL))));
END;
$$;

REVOKE ALL ON FUNCTION ops.member_reset_protected(uuid, uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.member_reset_protected(uuid, uuid) TO notrelix_app;

CREATE OR REPLACE FUNCTION ops.reset_member_mfa(
    p_workspace uuid, p_member uuid, p_now timestamptz, p_ip_address text, p_user_agent text)
RETURNS boolean
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v_caller uuid := ops.current_user_id();
    v_account uuid := ops.current_account_id();
BEGIN
    IF p_workspace IS NULL OR p_member IS NULL OR p_now IS NULL
       OR ops.current_request_scope() <> 'app'
       OR v_caller IS NULL OR v_account IS NULL
       OR p_workspace IS DISTINCT FROM ops.current_workspace_id()
       OR p_member = v_caller THEN
        RETURN false;
    END IF;

    -- Both memberships of this workspace and every membership of the member stay as they are until the commit.
    PERFORM 1 FROM workspace.workspace_members m
      WHERE m.user_id = p_member OR (m.workspace_id = p_workspace AND m.user_id = v_caller)
      ORDER BY m.id
        FOR UPDATE;

    IF NOT EXISTS (
           SELECT 1 FROM workspace.workspace_members o
            WHERE o.workspace_id = p_workspace AND o.account_id = v_account
              AND o.user_id = v_caller AND o.role = 'Owner' AND o.status = 'Active')
       OR NOT EXISTS (
           SELECT 1 FROM workspace.workspace_members t
            WHERE t.workspace_id = p_workspace AND t.account_id = v_account
              AND t.user_id = p_member AND t.status = 'Active' AND t.role <> 'Guest')
       OR ops.member_reset_protected(p_workspace, p_member)
       OR ops.member_active_elsewhere(v_account, p_workspace, p_member) THEN
        RETURN false;
    END IF;

    UPDATE identity.user_mfa_methods
       SET status = 'Disabled', is_primary = false, disabled_at = p_now,
           updated_at = p_now, updated_by = p_member, version = version + 1
     WHERE user_id = p_member AND status = 'Active';

    UPDATE identity.mfa_recovery_batches
       SET invalidated_at = p_now, updated_at = p_now, updated_by = v_caller, version = version + 1
     WHERE user_id = p_member AND invalidated_at IS NULL;

    UPDATE identity.user_security_settings
       SET is_mfa_enabled = false, preferred_mfa_method = NULL, last_security_review_at = p_now,
           updated_at = p_now, updated_by = p_member, version = version + 1
     WHERE user_id = p_member AND is_mfa_enabled;

    UPDATE identity.user_sessions
       SET status = 'Revoked', revoked_at = p_now, updated_at = p_now, updated_by = p_member, version = version + 1
     WHERE user_id = p_member AND status = 'Active';

    INSERT INTO identity.user_security_activity (id, user_id, event_type, occurred_at, ip_address, user_agent)
    VALUES (gen_random_uuid(), p_member, 'MfaReset', p_now, left(p_ip_address, 45), left(p_user_agent, 512));

    INSERT INTO audit.security_events (
        id, user_id, event_type, severity, outcome, ip_address, user_agent, metadata_json, occurred_at, recorded_at)
    VALUES (
        gen_random_uuid(), p_member, 'Identity.MfaReset', 'Info', 'Succeeded', p_ip_address, p_user_agent,
        jsonb_build_object('actorUserId', v_caller), p_now, p_now);

    RETURN true;
END;
$$;

REVOKE ALL ON FUNCTION ops.reset_member_mfa(uuid, uuid, timestamptz, text, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.reset_member_mfa(uuid, uuid, timestamptz, text, text) TO notrelix_app;
