-- =============================================================================
-- 042_billing_sales_requests.sql — Contact-sales requests written through one bounded function
-- =============================================================================
-- A billing manager asks to talk to sales about a contract-priced plan. The request is commercial billing state, so the
-- application login has no INSERT, UPDATE or DELETE on billing.sales_requests (as 021 does for the other commercial
-- tables). The row is written by ops.record_sales_request, which takes the facts of one request, checks them against the
-- request scope, and returns the stored request. A person reads the requests of their own account only (the scoped
-- SELECT policy); the platform operator reads all of them and writes none.
--
--   ops.record_sales_request  stores one request, or returns the account's request of the same plan family that is
--                             younger than p_window_days (created = false): a retry, or a second click, stores nothing.
-- =============================================================================

SELECT ops.apply_scoped_business_policies('billing', 'sales_requests', true);

DO $$
DECLARE
    p text;
BEGIN
    IF ops.table_exists('billing', 'sales_requests') THEN
        EXECUTE 'REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON billing.sales_requests FROM notrelix_app, notrelix_auth';
        FOREACH p IN ARRAY ARRAY['p_app_insert', 'p_app_update', 'p_app_delete']
        LOOP
            EXECUTE format('DROP POLICY IF EXISTS %I ON billing.sales_requests', p);
        END LOOP;

        -- 020 takes the support policy off every tenant table; the helper above brings it back, so it goes again here.
        EXECUTE 'DROP POLICY IF EXISTS p_support_select ON billing.sales_requests';

        EXECUTE 'GRANT SELECT ON billing.sales_requests TO notrelix_operator';
        PERFORM ops.create_policy('billing', 'sales_requests', 'p_operator_select', 'SELECT', 'notrelix_operator', 'true', NULL);
    END IF;
END $$;

CREATE OR REPLACE FUNCTION ops.record_sales_request(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_plan_family text,
    p_at timestamptz,
    p_window_days integer)
RETURNS TABLE (id uuid, requested_at timestamptz, created boolean)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
DECLARE
    v_existing record;
    v_id uuid;
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL THEN
        RAISE EXCEPTION 'A sales request needs its account, workspace and person' USING ERRCODE = '22023';
    END IF;
    -- The request scope must name this account and this person. Another account or person, and no scope at all, get
    -- the same error, so nothing about another account is disclosed.
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RAISE EXCEPTION 'Sales request access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Sales request access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF p_plan_family IS NULL OR p_plan_family !~ '^[a-z][a-z0-9-]*$' OR length(p_plan_family) > 64 THEN
        RAISE EXCEPTION 'Invalid plan family' USING ERRCODE = '22023';
    END IF;
    IF p_at IS NULL OR p_window_days IS NULL OR p_window_days < 1 OR p_window_days > 366 THEN
        RAISE EXCEPTION 'A sales request needs its time and a window of 1 to 366 days' USING ERRCODE = '22023';
    END IF;

    -- One request per account and plan family at a time: concurrent first requests take the same advisory lock.
    PERFORM pg_advisory_xact_lock(hashtextextended(p_account::text || ':' || p_plan_family, 0));

    SELECT s.id AS sid, s.requested_at AS sat INTO v_existing
      FROM billing.sales_requests s
     WHERE s.account_id = p_account AND s.plan_family = p_plan_family
       AND s.requested_at > p_at - make_interval(days => p_window_days)
     ORDER BY s.requested_at DESC
     LIMIT 1;

    IF FOUND THEN
        RETURN QUERY SELECT v_existing.sid, v_existing.sat, false;
        RETURN;
    END IF;

    v_id := gen_random_uuid();
    INSERT INTO billing.sales_requests (id, account_id, origin_workspace_id, requested_by, plan_family, requested_at)
    VALUES (v_id, p_account, p_workspace, p_user, p_plan_family, p_at);
    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (gen_random_uuid(), p_account, 'BillingSalesRequested', p_user,
            'Talking to sales about the ' || p_plan_family || ' plan was requested.', p_at);
    RETURN QUERY SELECT v_id, p_at, true;
END;
$$;

REVOKE ALL ON FUNCTION ops.record_sales_request(uuid, uuid, uuid, text, timestamptz, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.record_sales_request(uuid, uuid, uuid, text, timestamptz, integer) TO notrelix_app;
