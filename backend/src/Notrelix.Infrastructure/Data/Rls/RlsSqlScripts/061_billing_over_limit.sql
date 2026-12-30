-- =============================================================================
-- 061_billing_over_limit.sql — What is over a plan limit, in the order it was added
-- =============================================================================
-- Seat and rule limits are account-wide, while a caller's row visibility stops at the workspaces they hold. These
-- functions return one row per counted seat or rule slot of the account, oldest first, and put a name or an id on a row
-- only when the caller may see it: every other row is a bare placeholder, so the caller learns how many and nothing
-- else. Same access rule as 018: a caller who does not hold the named workspace gets no row.
-- =============================================================================

-- A person is identified only when they are an active member of a workspace where the caller works as a member.
CREATE OR REPLACE FUNCTION ops.billing_seat_order(p_account uuid, p_workspace uuid, p_guest boolean)
RETURNS TABLE (user_id uuid)
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
#variable_conflict use_column
BEGIN
    IF p_account IS NULL OR NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RETURN;
    END IF;

    RETURN QUERY
    WITH members AS (
        SELECT m.workspace_id, m.user_id, m.created_at,
               CASE WHEN m.role = 'Guest'
                    THEN ops.billing_takes_guest_seat(m.account_id, m.workspace_id, m.user_id, m.role)
                    ELSE false END AS guest
          FROM workspace.workspace_members m
          JOIN workspace.workspaces w ON w.id = m.workspace_id
         WHERE m.account_id = p_account AND w.deleted_at IS NULL AND m.status = 'Active'),
    mine AS (SELECT c.workspace_id FROM members c WHERE c.user_id = ops.current_user_id() AND NOT c.guest)
    SELECT CASE WHEN EXISTS (
               SELECT 1 FROM members v JOIN mine ON mine.workspace_id = v.workspace_id WHERE v.user_id = s.user_id)
           THEN s.user_id END
      FROM members s
     WHERE s.guest = p_guest
     GROUP BY s.user_id
     ORDER BY MIN(s.created_at), s.user_id;
END;
$$;

-- A rule holds its slot while it is enabled, or while the platform keeps it off with a reason, in a workspace that is not
-- deleted (ops.billing_capacity_used counts the same). Its name is read only by
-- the Owner of its workspace: an Owner is never narrowed by a custom role, so nobody else's permission has to be guessed.
CREATE OR REPLACE FUNCTION ops.billing_rule_slot_order(p_account uuid, p_workspace uuid)
RETURNS TABLE (name text)
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
#variable_conflict use_column
BEGIN
    IF p_account IS NULL OR NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RETURN;
    END IF;

    RETURN QUERY
    SELECT CASE WHEN ops.is_workspace_owner(r.account_id, r.workspace_id)
                THEN r.name::text END
      FROM automation.automation_rules r
      JOIN workspace.workspaces w ON w.id = r.workspace_id
     WHERE r.account_id = p_account AND w.deleted_at IS NULL AND r.status <> 'Archived' AND r.deleted_at IS NULL
       AND (r.status = 'Active' OR r.disabled_reason IS NOT NULL)
     ORDER BY r.created_at, r.id;
END;
$$;

REVOKE ALL ON FUNCTION ops.billing_seat_order(uuid, uuid, boolean) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.billing_rule_slot_order(uuid, uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.billing_seat_order(uuid, uuid, boolean) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.billing_rule_slot_order(uuid, uuid) TO notrelix_app;
