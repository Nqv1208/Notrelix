-- =============================================================================
-- 018_billing_usage.sql — Account-wide usage counts for Billing
-- =============================================================================
-- Seat and storage limits are account-scoped, so their usage sums across every workspace of the account,
-- while a caller's row visibility stops at the workspaces they hold. These functions return only counts (never
-- rows) and only to a caller who holds the named workspace (or is invited to it), or who holds the account when no
-- workspace is named (a workspace is being created), after Application authorization has run. They do not widen what
-- any table exposes.
-- A caller without that access gets NO ROW, never a zero: a zero reads as "nothing is used" and would admit everybody.
-- =============================================================================

-- The kind of seat one active membership takes. A Guest whose active custom role is based on Member or Admin works as a
-- member and takes a member seat; every other membership takes the seat of its built-in role.
-- A directory's provisioning principal may count seats too; 062_scim.sql gives this its body.
DO $$
BEGIN
    IF to_regprocedure('ops.has_scim_scope(uuid)') IS NULL THEN
        CREATE FUNCTION ops.has_scim_scope(p_account uuid) RETURNS boolean LANGUAGE sql STABLE AS 'SELECT false';
    END IF;
END $$;

CREATE OR REPLACE FUNCTION ops.billing_takes_guest_seat(p_account uuid, p_workspace uuid, p_user uuid, p_role text)
RETURNS boolean
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
    SELECT p_role = 'Guest' AND NOT EXISTS (
        SELECT 1
          FROM governance.member_role_assignments a
          JOIN governance.custom_roles r ON r.id = a.custom_role_id
         WHERE a.account_id = p_account AND a.workspace_id = p_workspace AND a.member_id = p_user
           AND r.account_id = p_account AND r.status = 'Active' AND r.base_role <> 'Guest');
$$;

-- The bytes of every file the account stores: attachments of items, pages and chat messages whose object is not erased yet.
-- NULL without access. Read on every upload, so it goes through the covering index ix_attachments_account_stored_bytes: only
-- the account's own entries, and no table page either once the table is vacuumed.
CREATE OR REPLACE FUNCTION ops.billing_storage_used(p_account uuid, p_workspace uuid)
RETURNS bigint
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
BEGIN
    IF p_account IS NULL OR NOT (ops.has_workspace_access(p_account, p_workspace) OR ops.has_scim_scope(p_account)) THEN
        RETURN NULL;
    END IF;

    RETURN (SELECT COALESCE(SUM(a.file_size), 0)::bigint
              FROM collab.attachments a
             WHERE a.account_id = p_account AND a.storage_key IS NOT NULL AND a.purged_at IS NULL);
END;
$$;

CREATE OR REPLACE FUNCTION ops.billing_account_usage(p_account uuid, p_workspace uuid)
RETURNS TABLE (member_seats integer, guest_seats integer, storage_bytes bigint)
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
BEGIN
    IF p_account IS NULL OR NOT (ops.has_workspace_access(p_account, p_workspace) OR ops.has_scim_scope(p_account)) THEN
        RETURN;
    END IF;

    RETURN QUERY
    WITH seats AS (
        -- The role is tested first: the function is not inlined, and this count runs while the account's lock is held.
        SELECT m.user_id,
               CASE WHEN m.role = 'Guest'
                    THEN ops.billing_takes_guest_seat(m.account_id, m.workspace_id, m.user_id, m.role)
                    ELSE false END AS guest
          FROM workspace.workspace_members m
          JOIN workspace.workspaces w ON w.id = m.workspace_id
         WHERE m.account_id = p_account AND w.deleted_at IS NULL AND m.status = 'Active')
    SELECT
        (SELECT COUNT(DISTINCT s.user_id)::integer FROM seats s WHERE NOT s.guest),
        (SELECT COUNT(DISTINCT s.user_id)::integer FROM seats s WHERE s.guest),
        ops.billing_storage_used(p_account, p_workspace);
END;
$$;

CREATE OR REPLACE FUNCTION ops.billing_has_seat(p_account uuid, p_workspace uuid, p_user uuid, p_guest boolean)
RETURNS boolean
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
BEGIN
    IF p_account IS NULL OR p_user IS NULL
       OR NOT (ops.has_workspace_access(p_account, p_workspace) OR ops.has_scim_scope(p_account)) THEN
        RETURN false;
    END IF;

    RETURN EXISTS (
        SELECT 1
          FROM workspace.workspace_members m
          JOIN workspace.workspaces w ON w.id = m.workspace_id
         WHERE m.account_id = p_account AND m.user_id = p_user AND w.deleted_at IS NULL
           AND m.status = 'Active'
           AND ops.billing_takes_guest_seat(m.account_id, m.workspace_id, m.user_id, m.role) = p_guest);
END;
$$;

-- What the account holds of a metered capability (automation rules): the ledger of every workspace that is not deleted, so a
-- deleted workspace takes no slot and a restored one counts again. NULL without access.
CREATE OR REPLACE FUNCTION ops.billing_capacity_used(p_account uuid, p_workspace uuid, p_feature text)
RETURNS numeric
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
BEGIN
    IF p_account IS NULL OR NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RETURN NULL;
    END IF;

    RETURN (SELECT COALESCE(SUM(l.delta), 0)
              FROM billing.feature_usage_ledger l
              JOIN workspace.workspaces w ON w.id = l.workspace_id
             WHERE l.account_id = p_account AND l.feature_code = p_feature AND w.deleted_at IS NULL);
END;
$$;

REVOKE ALL ON FUNCTION ops.billing_takes_guest_seat(uuid, uuid, uuid, text) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.billing_storage_used(uuid, uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.billing_capacity_used(uuid, uuid, text) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.billing_account_usage(uuid, uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.billing_has_seat(uuid, uuid, uuid, boolean) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.billing_storage_used(uuid, uuid) TO notrelix_app, notrelix_worker;
GRANT EXECUTE ON FUNCTION ops.billing_capacity_used(uuid, uuid, text) TO notrelix_app, notrelix_worker;
GRANT EXECUTE ON FUNCTION ops.billing_account_usage(uuid, uuid) TO notrelix_app, notrelix_worker;
GRANT EXECUTE ON FUNCTION ops.billing_has_seat(uuid, uuid, uuid, boolean) TO notrelix_app, notrelix_worker;
