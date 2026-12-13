-- =============================================================================
-- 045_account_owner_step_down.sql — The Owner who hands the Account over steps down through one bounded function
-- =============================================================================
-- ops.set_account_member_grant (039) refuses a change to the caller's own grant, and that rule stays. An ownership transfer
-- needs exactly one self change: the Owner who just promoted another person to Owner lowers their own role. It is written by
-- ops.step_down_account_owner, which touches nobody but the caller and only when another active Owner already holds the
-- Account (the promotion of the new Owner runs first, in the same transaction, through set_account_member_grant).
--
--   ops.step_down_account_owner  the caller, an active Owner of the request's Account, becomes Admin, Member, BillingAdmin or
--                                SecurityAdmin. Refused when another active Owner grant does not already exist.
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.step_down_account_owner(
    p_account uuid, p_role text, p_at timestamptz)
RETURNS void
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, account, authz, ops, pg_temp
AS $$
DECLARE
    v_caller uuid := ops.current_user_id();
BEGIN
    IF p_account IS NULL OR p_at IS NULL
       OR p_role NOT IN ('Admin', 'Member', 'BillingAdmin', 'SecurityAdmin')
       OR ops.current_request_scope() <> 'app'
       OR v_caller IS NULL
       OR p_account IS DISTINCT FROM ops.current_account_id()
       OR NOT ops.is_account_admin(p_account) THEN
        RAISE EXCEPTION 'Owner step-down denied for the current scope' USING ERRCODE = '42501';
    END IF;

    PERFORM 1 FROM account.accounts a WHERE a.id = p_account FOR UPDATE;

    -- the caller is an active Owner of this Account
    IF NOT EXISTS (SELECT 1 FROM account.account_members m
                    WHERE m.account_id = p_account AND m.user_id = v_caller
                      AND m.role = 'Owner' AND m.status = 'Active' AND m.deleted_at IS NULL) THEN
        RAISE EXCEPTION 'Owner step-down denied: only an active Owner steps down' USING ERRCODE = '42501';
    END IF;

    -- the Account always keeps an active Owner: someone else already holds the Owner grant (the promotion ran first)
    IF NOT EXISTS (SELECT 1 FROM authz.access_grants g
                    WHERE g.account_id = p_account AND g.workspace_id IS NULL AND g.user_id <> v_caller
                      AND g.membership_status = 'Active' AND g.revoked_at IS NULL AND 'Owner' = ANY (g.role_codes)) THEN
        RAISE EXCEPTION 'Owner step-down denied: the last active Owner stays' USING ERRCODE = '42501';
    END IF;

    UPDATE authz.access_grants g
       SET role_codes = ARRAY[p_role]::text[],
           is_account_admin = (p_role = 'Admin'),
           updated_at = p_at
     WHERE g.account_id = p_account AND g.workspace_id IS NULL AND g.user_id = v_caller;
END;
$$;

REVOKE ALL ON FUNCTION ops.step_down_account_owner(uuid, text, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.step_down_account_owner(uuid, text, timestamptz) TO notrelix_app;
