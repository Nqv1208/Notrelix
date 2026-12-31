-- =============================================================================
-- 062_scim.sql — Directory provisioning (SCIM): one principal per directory token
-- =============================================================================
-- A SCIM call carries no person. ops.enter_scim_scope finds the directory by the SHA-256 digest of its bearer token and
-- binds the transaction to that directory's Account. The scope has no grant: it satisfies no tenant policy except the
-- few listed at the end (its own link rows; the subscription and granted limits, read only, for the plan and seat
-- checks). Every write to another owner's table goes through the functions below, which take no Account argument: the
-- Account is the one the database derived from the token.
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.has_scim_scope(p_account uuid)
RETURNS boolean
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
    SELECT p_account IS NOT NULL
       AND ops.current_request_scope() = 'token'
       AND ops.current_setting_text('app.scope_token_purpose') = 'scim'
       AND p_account = ops.current_setting_uuid('app.scope_account_id');
$$;

-- The Account the current SCIM scope is bound to, or null.
CREATE OR REPLACE FUNCTION ops.scim_account()
RETURNS uuid
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
    SELECT CASE WHEN ops.has_scim_scope(ops.current_setting_uuid('app.scope_account_id'))
                THEN ops.current_setting_uuid('app.scope_account_id') END;
$$;

CREATE OR REPLACE FUNCTION ops.enter_scim_scope(p_token_hash text)
RETURNS TABLE (directory_id uuid, account_id uuid, operating boolean, default_workspace_ids uuid[], default_workspace_role text)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v record;
BEGIN
    IF p_token_hash IS NULL OR length(p_token_hash) <> 64 THEN
        RETURN;
    END IF;

    SELECT d.id, d.account_id, a.status IN ('Active', 'Trialing') AS operating, d.default_workspace_ids, d.default_workspace_role::text AS role
      INTO v
      FROM account.scim_directories d
      JOIN account.accounts a ON a.id = d.account_id AND a.deleted_at IS NULL
     WHERE d.bearer_token_hash = p_token_hash AND d.status = 'Active';
    IF NOT FOUND THEN
        RETURN;
    END IF;

    PERFORM set_config('app.request_scope', 'token', true);
    PERFORM set_config('app.scope_token_purpose', 'scim', true);
    PERFORM set_config('app.scope_token_hash', '', true);
    PERFORM set_config('app.scope_account_id', v.account_id::text, true);
    PERFORM set_config('app.scope_workspace_id', '', true);
    PERFORM set_config('app.scope_form_id', '', true);
    PERFORM set_config('app.scope_user_id', '', true);
    PERFORM set_config('app.scope_invitee_id', '', true);
    PERFORM set_config('app.current_user_id', '', true);
    PERFORM set_config('app.current_account_id', '', true);
    PERFORM set_config('app.current_workspace_id', '', true);
    RETURN QUERY SELECT v.id, v.account_id, v.operating, v.default_workspace_ids, v.role;
END;
$$;

-- What the directory may know about an address: only for a domain the Account has Verified. taken_elsewhere means the
-- person is a member of another organisation's Account (their own personal Account does not count). user_active is false
-- for an unconfirmed address too: anybody can register a colleague's address, so it is never linked (as in SSO sign-in).
CREATE OR REPLACE FUNCTION ops.scim_person(p_email text)
RETURNS TABLE (domain_verified boolean, user_id uuid, user_active boolean, taken_elsewhere boolean)
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v_account uuid := ops.scim_account();
    v_user record;
BEGIN
    IF v_account IS NULL OR p_email IS NULL THEN
        RETURN;
    END IF;
    IF NOT ops.sso_domain_verified(v_account, split_part(p_email, '@', 2)) THEN
        RETURN QUERY SELECT false, NULL::uuid, false, false;
        RETURN;
    END IF;

    SELECT u.id, (u.status = 'Active' AND u.deleted_at IS NULL AND u.email_confirmed) AS active INTO v_user
      FROM identity.users u WHERE u.normalized_email = lower(btrim(p_email));
    IF NOT FOUND THEN
        RETURN QUERY SELECT true, NULL::uuid, false, false;
        RETURN;
    END IF;

    RETURN QUERY SELECT true, v_user.id, v_user.active, EXISTS (
        SELECT 1 FROM account.account_members m
          JOIN account.accounts a ON a.id = m.account_id AND a.deleted_at IS NULL
         WHERE m.user_id = v_user.id AND m.account_id <> v_account AND a.type <> 'Personal'
           AND m.deleted_at IS NULL AND m.status IN ('Active', 'Suspended'));
END;
$$;

-- A new person: no password, email confirmed (the Account verified the domain), exactly what company sign-in creates.
CREATE OR REPLACE FUNCTION ops.scim_create_person(p_user uuid, p_email text, p_name text, p_password_hash text, p_now timestamptz)
RETURNS void
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v_account uuid := ops.scim_account();
BEGIN
    IF v_account IS NULL OR NOT ops.sso_domain_verified(v_account, split_part(p_email, '@', 2)) THEN
        RAISE EXCEPTION 'Directory user creation denied for the current scope' USING ERRCODE = '42501';
    END IF;

    INSERT INTO identity.users (id, email, normalized_email, name, password_hash, has_password_credential, status,
                                email_confirmed, email_confirmed_at, created_at, version)
    VALUES (p_user, lower(btrim(p_email)), lower(btrim(p_email)), p_name, p_password_hash, false, 'Active', true, p_now, p_now, 0);
END;
$$;

CREATE OR REPLACE FUNCTION ops.scim_rename_person(p_user uuid, p_name text, p_now timestamptz)
RETURNS void
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
BEGIN
    UPDATE identity.users u
       SET name = p_name, updated_at = p_now, version = u.version + 1
     WHERE u.id = p_user AND u.name <> p_name
       AND EXISTS (SELECT 1 FROM account.scim_users s
                    WHERE s.account_id = ops.scim_account() AND s.user_id = p_user AND s.created_by_directory)
       -- Not once the person belongs to another organization: their name is that one's to manage.
       AND EXISTS (SELECT 1 FROM ops.scim_person(u.normalized_email) p WHERE p.domain_verified AND NOT p.taken_elsewhere);
END;
$$;

CREATE OR REPLACE FUNCTION ops.scim_audit(p_account uuid, p_kind text, p_user uuid, p_summary text, p_now timestamptz)
RETURNS void
LANGUAGE sql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (gen_random_uuid(), p_account, p_kind, p_user, p_summary, p_now);
$$;

-- Makes the person an active member of the Account. A new member is a Member; a reactivated one keeps a billing or
-- security role but never comes back as Owner or Admin. 'denied' for a person the directory may not take.
CREATE OR REPLACE FUNCTION ops.scim_join_member(p_user uuid, p_now timestamptz)
RETURNS text
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v_account uuid := ops.scim_account();
    v_email text;
    v_role text;
    v_status text;
BEGIN
    IF v_account IS NULL OR p_user IS NULL THEN
        RETURN 'denied';
    END IF;
    SELECT u.normalized_email INTO v_email FROM identity.users u
     WHERE u.id = p_user AND u.deleted_at IS NULL AND u.email_confirmed;
    IF v_email IS NULL OR NOT EXISTS (SELECT 1 FROM ops.scim_person(v_email) p WHERE p.domain_verified AND NOT p.taken_elsewhere) THEN
        RETURN 'denied';
    END IF;

    PERFORM 1 FROM account.accounts a WHERE a.id = v_account FOR UPDATE;
    SELECT m.role, m.status INTO v_role, v_status
      FROM account.account_members m WHERE m.account_id = v_account AND m.user_id = p_user;
    IF v_status = 'Active' THEN
        RETURN 'active';
    END IF;

    IF v_status IS NULL THEN
        v_role := 'Member';
        INSERT INTO account.account_members (id, account_id, user_id, role, status, created_at, created_by)
        VALUES (gen_random_uuid(), v_account, p_user, v_role, 'Active', p_now, p_user);
    ELSE
        v_role := CASE WHEN v_role IN ('Owner', 'Admin') THEN 'Member' ELSE v_role END;
        UPDATE account.account_members m
           SET role = v_role, status = 'Active', deleted_at = NULL, deleted_by = NULL, delete_reason = NULL, updated_at = p_now
         WHERE m.account_id = v_account AND m.user_id = p_user;
    END IF;

    INSERT INTO authz.access_grants AS g (
        id, account_id, workspace_id, user_id, source_context, membership_status, role_codes,
        permission_codes, is_account_admin, is_workspace_admin, granted_at, updated_at)
    VALUES (
        gen_random_uuid(), v_account, NULL, p_user, 'Account', 'Active', ARRAY[v_role]::text[],
        ARRAY[]::text[], false, false, p_now, p_now)
    ON CONFLICT (account_id, user_id) WHERE workspace_id IS NULL DO UPDATE
       SET membership_status = 'Active', role_codes = EXCLUDED.role_codes, is_account_admin = false,
           revoked_at = NULL, updated_at = p_now;

    PERFORM ops.scim_audit(v_account, 'DirectoryMemberProvisioned', p_user, 'Provisioned by the directory as ' || v_role, p_now);
    RETURN 'joined';
END;
$$;

-- Ends the person's access to this Account and everything in it, keeping their content: membership and workspace
-- memberships suspended, grants revoked, API tokens of this Account's workspaces revoked, every session revoked.
-- 'last-owner' changes nothing. Returns the workspaces they were suspended in, for the realtime cut-off.
CREATE OR REPLACE FUNCTION ops.scim_end_member(p_user uuid, p_now timestamptz)
RETURNS TABLE (outcome text, workspace_ids uuid[])
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v_account uuid := ops.scim_account();
    v_role text;
    v_status text;
    v_workspaces uuid[];
BEGIN
    IF v_account IS NULL OR p_user IS NULL THEN
        RETURN QUERY SELECT 'denied'::text, '{}'::uuid[];
        RETURN;
    END IF;

    PERFORM 1 FROM account.accounts a WHERE a.id = v_account FOR UPDATE;
    SELECT m.role, m.status INTO v_role, v_status
      FROM account.account_members m WHERE m.account_id = v_account AND m.user_id = p_user AND m.deleted_at IS NULL;
    -- A repeat ends nothing again: no second audit row, no sessions revoked a second time.
    -- Access left behind without an active membership (a removed member, a guest) is still ended.
    IF v_status IS DISTINCT FROM 'Active'
        AND NOT EXISTS (SELECT 1 FROM workspace.workspace_members w
                         WHERE w.account_id = v_account AND w.user_id = p_user AND w.status = 'Active')
        AND NOT EXISTS (SELECT 1 FROM authz.access_grants g
                         WHERE g.account_id = v_account AND g.user_id = p_user AND g.revoked_at IS NULL)
        AND NOT EXISTS (SELECT 1 FROM identity.api_tokens t
                         WHERE t.account_id = v_account AND t.user_id = p_user AND t.status = 'Active') THEN
        RETURN QUERY SELECT 'none'::text, '{}'::uuid[];
        RETURN;
    END IF;
    IF v_role = 'Owner' AND v_status = 'Active' AND NOT EXISTS (
           SELECT 1 FROM account.account_members m
            WHERE m.account_id = v_account AND m.user_id <> p_user
              AND m.role = 'Owner' AND m.status = 'Active' AND m.deleted_at IS NULL) THEN
        RETURN QUERY SELECT 'last-owner'::text, '{}'::uuid[];
        RETURN;
    END IF;

    UPDATE account.account_members m SET status = 'Suspended', updated_at = p_now
     WHERE m.account_id = v_account AND m.user_id = p_user AND m.status = 'Active';

    WITH suspended AS (
        UPDATE workspace.workspace_members m SET status = 'Suspended', updated_at = p_now
         WHERE m.account_id = v_account AND m.user_id = p_user AND m.status = 'Active'
        RETURNING m.workspace_id)
    SELECT COALESCE(array_agg(s.workspace_id), '{}') INTO v_workspaces FROM suspended s;

    UPDATE authz.access_grants g SET revoked_at = p_now, updated_at = p_now
     WHERE g.account_id = v_account AND g.user_id = p_user AND g.revoked_at IS NULL;

    DELETE FROM governance.member_role_assignments a WHERE a.account_id = v_account AND a.member_id = p_user;

    UPDATE identity.api_tokens t
       SET status = 'Revoked', revoked_at = p_now, revoked_reason = 'UserDisabled', updated_at = p_now
     WHERE t.account_id = v_account AND t.user_id = p_user AND t.status = 'Active';

    UPDATE identity.user_sessions s
       SET status = 'Revoked', revoked_at = p_now, updated_at = p_now, version = s.version + 1
     WHERE s.user_id = p_user AND s.status = 'Active';

    PERFORM ops.scim_audit(v_account, 'DirectoryMemberDeprovisioned', p_user, 'Deprovisioned by the directory', p_now);
    RETURN QUERY SELECT 'ended'::text, v_workspaces;
END;
$$;

-- Adds or reactivates an active Account member in one workspace of this Account, as Member or Viewer only. An existing
-- active membership keeps its role; a workspace that is gone or belongs to another Account is skipped.
CREATE OR REPLACE FUNCTION ops.scim_join_workspace(p_workspace uuid, p_user uuid, p_role text, p_now timestamptz)
RETURNS boolean
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v_account uuid := ops.scim_account();
    v_status text;
BEGIN
    IF v_account IS NULL OR p_role NOT IN ('Member', 'Viewer')
       OR NOT EXISTS (SELECT 1 FROM account.account_members m
                       WHERE m.account_id = v_account AND m.user_id = p_user AND m.status = 'Active' AND m.deleted_at IS NULL)
       OR NOT EXISTS (SELECT 1 FROM workspace.workspaces w
                       WHERE w.id = p_workspace AND w.account_id = v_account AND w.deleted_at IS NULL AND w.status = 'Active') THEN
        RETURN false;
    END IF;

    SELECT m.status INTO v_status FROM workspace.workspace_members m
     WHERE m.workspace_id = p_workspace AND m.user_id = p_user;
    IF v_status = 'Active' THEN
        RETURN true;
    END IF;

    IF v_status IS NULL THEN
        INSERT INTO workspace.workspace_members (id, account_id, workspace_id, user_id, role, status, created_at, created_by, version)
        VALUES (gen_random_uuid(), v_account, p_workspace, p_user, p_role, 'Active', p_now, p_user, 0);
    ELSE
        UPDATE workspace.workspace_members m SET role = p_role, status = 'Active', updated_at = p_now, version = m.version + 1
         WHERE m.workspace_id = p_workspace AND m.user_id = p_user;
        -- The person comes back as a plain Member or Viewer: a custom role they held before does not come back with them.
        DELETE FROM governance.member_role_assignments a
         WHERE a.account_id = v_account AND a.workspace_id = p_workspace AND a.member_id = p_user;
    END IF;

    UPDATE authz.access_grants g
       SET membership_status = 'Active', role_codes = ARRAY[p_role]::text[], is_workspace_admin = false, revoked_at = NULL, updated_at = p_now
     WHERE g.account_id = v_account AND g.workspace_id = p_workspace AND g.user_id = p_user;
    IF NOT FOUND THEN
        INSERT INTO authz.access_grants (
            id, account_id, workspace_id, user_id, source_context, membership_status, role_codes,
            permission_codes, is_account_admin, is_workspace_admin, granted_at, updated_at, source_version, metadata_json)
        VALUES (
            gen_random_uuid(), v_account, p_workspace, p_user, 'Workspace', 'Active', ARRAY[p_role]::text[],
            ARRAY[]::text[], false, false, p_now, p_now, 0, '{}'::jsonb);
    END IF;

    PERFORM ops.scim_audit(v_account, 'DirectoryWorkspaceProvisioned', p_user, 'Added to a workspace as ' || p_role, p_now);
    RETURN true;
END;
$$;

-- One row per changing call: the settings page reads the last sync and the recent failures from these.
CREATE OR REPLACE FUNCTION ops.scim_record_run(p_directory uuid, p_created int, p_updated int, p_disabled int, p_error text, p_now timestamptz)
RETURNS void
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
DECLARE
    v_account uuid := ops.scim_account();
BEGIN
    UPDATE account.scim_directories d SET last_sync_at = p_now WHERE d.id = p_directory AND d.account_id = v_account;
    IF NOT FOUND THEN
        RETURN;
    END IF;
    INSERT INTO account.scim_sync_runs (id, account_id, directory_id, status, started_at, finished_at,
                                        users_created, users_updated, users_disabled, error_message, created_at)
    VALUES (gen_random_uuid(), v_account, p_directory, CASE WHEN p_error IS NULL THEN 'Succeeded' ELSE 'Failed' END,
            p_now, p_now, p_created, p_updated, p_disabled, left(p_error, 500), p_now);
END;
$$;

DO $$
DECLARE
    f text;
BEGIN
    FOREACH f IN ARRAY ARRAY[
        'has_scim_scope(uuid)', 'scim_account()', 'scim_person(text)',
        'scim_create_person(uuid, text, text, text, timestamptz)', 'scim_rename_person(uuid, text, timestamptz)',
        'scim_join_member(uuid, timestamptz)', 'scim_end_member(uuid, timestamptz)',
        'scim_join_workspace(uuid, uuid, text, timestamptz)', 'scim_record_run(uuid, int, int, int, text, timestamptz)']
    LOOP
        EXECUTE format('REVOKE ALL ON FUNCTION ops.%s FROM PUBLIC', f);
        EXECUTE format('GRANT EXECUTE ON FUNCTION ops.%s TO notrelix_app', f);
    END LOOP;
END $$;
REVOKE ALL ON FUNCTION ops.scim_audit(uuid, text, uuid, text, timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.enter_scim_scope(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.enter_scim_scope(text) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.has_scim_scope(uuid) TO notrelix_worker;

SELECT ops.apply_scoped_business_policies('account', 'scim_users', true);
DO $$
BEGIN
    IF ops.table_exists('account', 'scim_users') THEN
        DROP POLICY IF EXISTS p_support_select ON account.scim_users;
        PERFORM ops.create_policy('account', 'scim_users', 'p_scim_select', 'SELECT', 'notrelix_app', 'ops.has_scim_scope(account_id)', NULL);
        PERFORM ops.create_policy('account', 'scim_users', 'p_scim_insert', 'INSERT', 'notrelix_app', NULL, 'ops.has_scim_scope(account_id)');
        PERFORM ops.create_policy('account', 'scim_users', 'p_scim_update', 'UPDATE', 'notrelix_app', 'ops.has_scim_scope(account_id)', 'ops.has_scim_scope(account_id)');
        PERFORM ops.create_policy('account', 'scim_users', 'p_scim_delete', 'DELETE', 'notrelix_app', 'ops.has_scim_scope(account_id)', NULL);
    END IF;
    IF ops.table_exists('billing', 'subscriptions') THEN
        PERFORM ops.create_policy('billing', 'subscriptions', 'p_scim_select', 'SELECT', 'notrelix_app', 'ops.has_scim_scope(account_id)', NULL);
    END IF;
    IF ops.table_exists('billing', 'entitlements') THEN
        PERFORM ops.create_policy('billing', 'entitlements', 'p_scim_select', 'SELECT', 'notrelix_app', 'ops.has_scim_scope(account_id)', NULL);
    END IF;
    -- The realtime cut-off of a changed person is sent through the outbox of the same transaction.
    IF ops.table_exists('messaging', 'outbox_messages') THEN
        PERFORM ops.create_policy('messaging', 'outbox_messages', 'p_app_insert_scim_scope', 'INSERT', 'notrelix_app', NULL, 'ops.has_scim_scope(account_id)');
    END IF;
END $$;
