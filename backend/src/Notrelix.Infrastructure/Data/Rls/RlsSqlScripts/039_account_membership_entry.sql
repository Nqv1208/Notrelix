-- =============================================================================
-- 039_account_membership_entry.sql — Account member directory, role grants, invitation accept, domain auto-join
-- =============================================================================
-- Four owner-defined functions, each with one narrow job, plus two account-table settings the administration needs
-- (the routes policy and the lifecycle status guard, at the end of this script). No invitation, member or grant policy is
-- created or widened.
--
--   ops.account_member_directory(account)       name and email of the Account's people, for its administrators only
--   ops.set_account_member_grant(...)           projects a member's role or standing onto the Account-level grant
--   ops.accept_account_invitation(hash, user)   claims one invitation by the digest of its link token
--   ops.join_account_by_verified_domain(user)   adds a person to the Accounts that auto-join their verified domain
--
-- The accept function is the anonymous token lookup of an Account invitation: it reads ONE invitation, by the
-- SHA-256 digest of a token only its holder knows, and answers a single word. It returns no row and exposes no
-- other invitation, member or address. Every refusal (unknown, used, revoked, expired, another address, closed
-- Account) is the same word, so a caller learns nothing about why.
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.account_member_directory(p_account uuid)
RETURNS TABLE (user_id uuid, name text, email text)
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, account, identity, ops, pg_temp
AS $$
    SELECT u.id, u.name::text, u.email::text
      FROM account.account_members m
      JOIN identity.users u ON u.id = m.user_id
     WHERE m.account_id = p_account
       AND m.deleted_at IS NULL
       AND p_account = ops.current_account_id()
       AND ops.is_account_admin(p_account);
$$;

-- Projects a member's Account role and standing onto the Account-level grant (the row the Account policies read).
-- Valid only in the tenant scope of that very Account and only for its administrators, and never a way around the
-- Owner rules, whatever the caller sends: the person must be a member of the Account (a), only an active Owner grants,
-- changes or removes the Owner or Admin role or an Owner's or Admin's grant (b), nobody changes their own grant (c), and the last active
-- Owner is never demoted, suspended or removed (d). The Account row is locked first so two owner changes run one by one.
-- The checks read the member rows as they stand BEFORE the request saves its own change.
CREATE OR REPLACE FUNCTION ops.set_account_member_grant(
    p_account uuid, p_user uuid, p_role text, p_state text, p_at timestamptz)
RETURNS void
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, account, authz, ops, pg_temp
AS $$
DECLARE
    v_caller uuid := ops.current_user_id();
    v_target_role text;
    v_target_status text;
BEGIN
    IF p_account IS NULL OR p_user IS NULL OR p_at IS NULL
       OR p_state NOT IN ('Active', 'Suspended', 'Removed')
       OR p_role NOT IN ('Owner', 'Admin', 'Member', 'BillingAdmin', 'SecurityAdmin')
       OR ops.current_request_scope() <> 'app'
       OR v_caller IS NULL
       OR p_account IS DISTINCT FROM ops.current_account_id()
       OR NOT ops.is_account_admin(p_account) THEN
        RAISE EXCEPTION 'Account member grant write denied for the current scope' USING ERRCODE = '42501';
    END IF;

    PERFORM 1 FROM account.accounts a WHERE a.id = p_account FOR UPDATE;

    -- (a) the person is a member of this Account
    SELECT m.role, m.status INTO v_target_role, v_target_status
      FROM account.account_members m
     WHERE m.account_id = p_account AND m.user_id = p_user AND m.deleted_at IS NULL;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Account member grant write denied: not a member of this Account' USING ERRCODE = '42501';
    END IF;

    -- (c) nobody changes their own grant
    IF p_user = v_caller THEN
        RAISE EXCEPTION 'Account member grant write denied: nobody changes their own grant' USING ERRCODE = '42501';
    END IF;

    -- (b) only an active Owner touches the Owner or Admin role, or an Owner's or Admin's grant
    IF (p_role IN ('Owner', 'Admin') OR v_target_role IN ('Owner', 'Admin'))
       AND NOT EXISTS (SELECT 1 FROM account.account_members m
                        WHERE m.account_id = p_account AND m.user_id = v_caller
                          AND m.role = 'Owner' AND m.status = 'Active' AND m.deleted_at IS NULL) THEN
        RAISE EXCEPTION 'Account member grant write denied: only an Owner changes an Owner or an Admin' USING ERRCODE = '42501';
    END IF;

    -- (d) the Account always keeps an active Owner
    IF v_target_role = 'Owner' AND v_target_status = 'Active'
       AND (p_role <> 'Owner' OR p_state <> 'Active')
       AND (SELECT count(*) FROM account.account_members m
             WHERE m.account_id = p_account AND m.role = 'Owner' AND m.status = 'Active' AND m.deleted_at IS NULL) <= 1 THEN
        RAISE EXCEPTION 'Account member grant write denied: the last active Owner stays' USING ERRCODE = '42501';
    END IF;

    INSERT INTO authz.access_grants AS g (
        id, account_id, workspace_id, user_id, source_context, membership_status, role_codes,
        permission_codes, is_account_admin, is_workspace_admin, granted_at, updated_at, revoked_at)
    VALUES (
        gen_random_uuid(), p_account, NULL, p_user, 'Account',
        CASE WHEN p_state = 'Suspended' THEN 'Suspended' ELSE 'Active' END,
        ARRAY[p_role]::text[], ARRAY[]::text[],
        p_state = 'Active' AND p_role IN ('Owner', 'Admin'), false, p_at, p_at,
        CASE WHEN p_state = 'Removed' THEN p_at END)
    ON CONFLICT (account_id, user_id) WHERE workspace_id IS NULL DO UPDATE
       SET membership_status = EXCLUDED.membership_status,
           role_codes = EXCLUDED.role_codes,
           is_account_admin = EXCLUDED.is_account_admin,
           revoked_at = EXCLUDED.revoked_at,
           updated_at = EXCLUDED.updated_at;
END;
$$;

-- Claims the invitation behind a link token for the signed-in person and makes them an Active Member with the
-- invited role. Returns 'accepted' (or 'already' when they are an Active member) with the Account, or 'invalid'.
CREATE OR REPLACE FUNCTION ops.accept_account_invitation(p_token_hash text, p_user uuid, p_now timestamptz)
RETURNS TABLE (o_outcome text, o_account_id uuid)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, account, authz, identity, ops, pg_temp
AS $$
DECLARE
    v_inv account.account_invitations%ROWTYPE;
    v_status text;
    v_deleted timestamptz;
BEGIN
    IF p_token_hash IS NULL OR p_user IS NULL OR p_now IS NULL
       OR ops.current_user_id() IS DISTINCT FROM p_user THEN
        RETURN QUERY SELECT 'invalid'::text, NULL::uuid;
        RETURN;
    END IF;

    SELECT i.* INTO v_inv
      FROM account.account_invitations i
     WHERE i.token_hash = p_token_hash
       FOR UPDATE;

    -- Accepting twice, or two accepts at once, is a no-op for the same person: the second sees the first's result.
    IF FOUND AND v_inv.status = 'Accepted' AND v_inv.updated_by = p_user
       AND EXISTS (SELECT 1 FROM account.account_members m
                    WHERE m.account_id = v_inv.account_id AND m.user_id = p_user AND m.status = 'Active' AND m.deleted_at IS NULL) THEN
        RETURN QUERY SELECT 'already'::text, v_inv.account_id;
        RETURN;
    END IF;

    IF NOT FOUND
       OR v_inv.status <> 'Pending'
       OR v_inv.expires_at <= p_now
       OR NOT EXISTS (SELECT 1 FROM account.accounts a
                       WHERE a.id = v_inv.account_id AND a.deleted_at IS NULL AND a.status IN ('Active', 'Trialing'))
       OR NOT EXISTS (SELECT 1 FROM identity.users u
                       WHERE u.id = p_user AND u.deleted_at IS NULL AND u.email_confirmed
                         AND u.normalized_email = lower(btrim(v_inv.email))) THEN
        RETURN QUERY SELECT 'invalid'::text, NULL::uuid;
        RETURN;
    END IF;

    SELECT m.status, m.deleted_at INTO v_status, v_deleted
      FROM account.account_members m
     WHERE m.account_id = v_inv.account_id AND m.user_id = p_user;

    IF FOUND THEN
        IF v_deleted IS NOT NULL OR v_status <> 'Active' THEN
            RETURN QUERY SELECT 'invalid'::text, NULL::uuid;
            RETURN;
        END IF;
    ELSE
        INSERT INTO account.account_members (id, account_id, user_id, role, status, created_at, created_by)
        VALUES (gen_random_uuid(), v_inv.account_id, p_user, v_inv.role, 'Active', p_now, p_user);

        INSERT INTO authz.access_grants AS g (
            id, account_id, workspace_id, user_id, source_context, membership_status, role_codes,
            permission_codes, is_account_admin, is_workspace_admin, granted_at, updated_at)
        VALUES (
            gen_random_uuid(), v_inv.account_id, NULL, p_user, 'Account', 'Active', ARRAY[v_inv.role]::text[],
            ARRAY[]::text[], v_inv.role IN ('Owner', 'Admin'), false, p_now, p_now)
        ON CONFLICT (account_id, user_id) WHERE workspace_id IS NULL DO UPDATE
           SET membership_status = 'Active', role_codes = EXCLUDED.role_codes,
               is_account_admin = EXCLUDED.is_account_admin, revoked_at = NULL, updated_at = EXCLUDED.updated_at;
    END IF;

    UPDATE account.account_invitations i
       SET status = 'Accepted', updated_at = p_now, updated_by = p_user, version = i.version + 1
     WHERE i.id = v_inv.id;

    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (gen_random_uuid(), v_inv.account_id, 'InvitationAccepted', p_user, 'Invitation accepted as ' || v_inv.role, p_now);

    RETURN QUERY SELECT CASE WHEN v_status IS NULL THEN 'accepted' ELSE 'already' END, v_inv.account_id;
END;
$$;

-- Adds the person, as Member only and never to a Workspace, to every open Account that holds the domain of their
-- CONFIRMED email as Verified with auto-join switched on. A person who ever had a membership row there (suspended,
-- removed or active) is left alone, so an administrator's decision is never undone by signing in. Returns the number joined.
-- Only for the person the request is signed in as: any other p_user joins nothing.
CREATE OR REPLACE FUNCTION ops.join_account_by_verified_domain(p_user uuid, p_now timestamptz)
RETURNS integer
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, account, authz, identity, ops, pg_temp
AS $$
DECLARE
    v_domain text;
    v_account uuid;
    v_joined integer := 0;
BEGIN
    IF p_user IS NULL OR p_now IS NULL OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RETURN 0;
    END IF;

    SELECT regexp_replace(u.normalized_email, '^.*@', '') INTO v_domain
      FROM identity.users u
     WHERE u.id = p_user AND u.deleted_at IS NULL AND u.email_confirmed;
    IF v_domain IS NULL OR v_domain = '' THEN
        RETURN 0;
    END IF;

    FOR v_account IN
        SELECT d.account_id
          FROM account.account_domains d
          JOIN account.accounts a ON a.id = d.account_id AND a.deleted_at IS NULL AND a.status IN ('Active', 'Trialing')
         WHERE lower(d.domain) = v_domain
           AND d.verification_status = 'Verified'
           AND d.auto_join_enabled
           AND NOT EXISTS (SELECT 1 FROM account.account_members m WHERE m.account_id = d.account_id AND m.user_id = p_user)
    LOOP
        INSERT INTO account.account_members (id, account_id, user_id, role, status, created_at, created_by)
        VALUES (gen_random_uuid(), v_account, p_user, 'Member', 'Active', p_now, p_user)
        ON CONFLICT (account_id, user_id) DO NOTHING;
        IF FOUND THEN
            INSERT INTO authz.access_grants AS g (
                id, account_id, workspace_id, user_id, source_context, membership_status, role_codes,
                permission_codes, is_account_admin, is_workspace_admin, granted_at, updated_at)
            VALUES (
                gen_random_uuid(), v_account, NULL, p_user, 'Account', 'Active', ARRAY['Member']::text[],
                ARRAY[]::text[], false, false, p_now, p_now)
            ON CONFLICT (account_id, user_id) WHERE workspace_id IS NULL DO NOTHING;
            INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
            VALUES (gen_random_uuid(), v_account, 'MemberAutoJoined', p_user, 'Joined as Member by verified domain', p_now);
            v_joined := v_joined + 1;
        END IF;
    END LOOP;
    RETURN v_joined;
END;
$$;

REVOKE ALL ON FUNCTION ops.account_member_directory(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.set_account_member_grant(uuid, uuid, text, text, timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.accept_account_invitation(text, uuid, timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.join_account_by_verified_domain(uuid, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.account_member_directory(uuid) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.set_account_member_grant(uuid, uuid, text, text, timestamptz) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.accept_account_invitation(text, uuid, timestamptz) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.join_account_by_verified_domain(uuid, timestamptz) TO notrelix_app;

-- -----------------------------------------------------------------------------
-- Workspace routes belong to the ACCOUNT. The table carries a workspace_id, but only as the link a route points at, so
-- the generic workspace rule (a grant in the linked workspace) hid or refused a route for the account administrator who
-- manages it. Routes now follow the Account rule every other account table uses for reading; the Application still
-- requires ManageAccount and checks that a linked Workspace belongs to the Account.
-- -----------------------------------------------------------------------------
-- Reads follow the Account rule; every write needs an Account administrator at the database, not only in the Application.
SELECT ops.apply_scope_expression_policies('account', 'workspace_routes', 'ops.has_account_access(account_id)', false);
SELECT ops.create_policy('account', 'workspace_routes', 'p_app_insert', 'INSERT', 'notrelix_app', NULL, 'ops.is_account_admin(account_id)');
SELECT ops.create_policy('account', 'workspace_routes', 'p_app_update', 'UPDATE', 'notrelix_app', 'ops.is_account_admin(account_id)', 'ops.is_account_admin(account_id)');
SELECT ops.create_policy('account', 'workspace_routes', 'p_app_delete', 'DELETE', 'notrelix_app', 'ops.is_account_admin(account_id)', NULL);
-- The support login reads no tenant content (020): the generic apply adds a support policy this table must not carry.
DROP POLICY IF EXISTS p_support_select ON account.workspace_routes;

-- -----------------------------------------------------------------------------
-- Closing and reopening an Account is the Owner's write on the lifecycle status column, which 021 withheld from the
-- application role (the platform operator owns suspension). The grant is returned together with a guard no application
-- request can get around: through the application login the status may only move Active -> Closed and Closed -> Active
-- (inside the 30-day reopen window counted from closed_at, which only this trigger sets), only in the tenant scope of
-- that very Account, and only by an active Owner of it. closed_at is stamped on closing and cleared on reopening, so a
-- later write to the row never extends the window. The operator console and the worker are other logins and are not
-- bound, but still get closed_at kept in step with the status.
-- -----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION ops.guard_account_status_change()
RETURNS trigger
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, account, ops, pg_temp
AS $$
BEGIN
    -- Only the application login is bound; the owner (migrator, superuser), the worker and the operator console are other logins.
    IF NOT pg_has_role(session_user, 'notrelix_app', 'member')
       OR pg_has_role(session_user, 'notrelix_migrator', 'member')
       OR EXISTS (SELECT 1 FROM pg_roles r WHERE r.rolname = session_user AND r.rolsuper) THEN
        NEW.closed_at := CASE WHEN NEW.status = 'Closed' THEN COALESCE(NEW.closed_at, now()) END;
        RETURN NEW;
    END IF;

    IF ops.current_request_scope() IS DISTINCT FROM 'app'
       OR ops.current_account_id() IS DISTINCT FROM NEW.id
       OR NOT EXISTS (SELECT 1 FROM account.account_members m
                       WHERE m.account_id = NEW.id AND m.user_id = ops.current_user_id()
                         AND m.role = 'Owner' AND m.status = 'Active' AND m.deleted_at IS NULL)
       OR NOT (
            (OLD.status IN ('Active', 'Trialing') AND NEW.status = 'Closed')
            OR (OLD.status = 'Closed' AND NEW.status = 'Active'
                AND OLD.closed_at IS NOT NULL AND OLD.closed_at >= now() - interval '30 days')) THEN
        RAISE EXCEPTION 'Account status change denied for the current scope' USING ERRCODE = '42501';
    END IF;

    NEW.closed_at := CASE WHEN NEW.status = 'Closed' THEN now() END;
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_account_status_guard ON account.accounts;
CREATE TRIGGER trg_account_status_guard
    BEFORE UPDATE OF status, closed_at ON account.accounts
    FOR EACH ROW
    WHEN (OLD.status IS DISTINCT FROM NEW.status OR OLD.closed_at IS DISTINCT FROM NEW.closed_at)
    EXECUTE FUNCTION ops.guard_account_status_change();

GRANT UPDATE (status, closed_at) ON account.accounts TO notrelix_app;
