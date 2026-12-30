-- =============================================================================
-- 044_billing_operations.sql — Checkout and portal operations written through one bounded function
-- =============================================================================
-- A billing manager asks for a hosted checkout or portal session. The request only stores an operation; a worker makes the
-- provider call and settles the row. The operation is commercial billing state, so the application login has no INSERT, UPDATE
-- or DELETE on billing.billing_operations (as 021 does for the other commercial tables). The row is written at request time by
-- ops.request_billing_operation, which takes the facts of one request, checks them against the request scope and the catalog,
-- and returns the stored operation. A person reads the operations of their own account only (the scoped SELECT policy); the
-- worker settles them under its own login and scope policy (p_worker_all).
--
--   ops.request_billing_operation  stores one operation, or answers with the same one (same id, or an equivalent one still
--                                  pending), so a retry or a second click stores nothing. Outcomes: Accepted, Existing,
--                                  IdConflict, AlreadySubscribed, NotPurchasable, NoCustomer.
-- =============================================================================

SELECT ops.apply_scoped_business_policies('billing', 'billing_operations', true);

DO $$
DECLARE
    p text;
BEGIN
    IF ops.table_exists('billing', 'billing_operations') THEN
        EXECUTE 'REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON billing.billing_operations FROM notrelix_app, notrelix_auth';
        FOREACH p IN ARRAY ARRAY['p_app_insert', 'p_app_update', 'p_app_delete']
        LOOP
            EXECUTE format('DROP POLICY IF EXISTS %I ON billing.billing_operations', p);
        END LOOP;

        -- 020 takes the support policy off every tenant table; the helper above brings it back, so it goes again here.
        EXECUTE 'DROP POLICY IF EXISTS p_support_select ON billing.billing_operations';
    END IF;
END $$;

CREATE OR REPLACE FUNCTION ops.request_billing_operation(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_operation uuid,
    p_kind text,
    p_plan_code text,
    p_at timestamptz)
RETURNS TABLE (outcome text, operation_id uuid, status text, plan_family text)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
DECLARE
    v_existing record;
    v_plan_id uuid;
    v_family text;
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL OR p_operation IS NULL THEN
        RAISE EXCEPTION 'A billing operation needs its account, workspace, person and id' USING ERRCODE = '22023';
    END IF;
    -- The request scope must name this account and this person. Another account or person, and no scope at all, get the same
    -- error, so nothing about another account is disclosed.
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RAISE EXCEPTION 'Billing operation access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Billing operation access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF p_kind IS NULL OR p_kind NOT IN ('Checkout', 'Portal') THEN
        RAISE EXCEPTION 'Unknown billing operation kind' USING ERRCODE = '22023';
    END IF;
    IF (p_kind = 'Checkout') <> (p_plan_code IS NOT NULL) THEN
        RAISE EXCEPTION 'A checkout names a plan and a portal session does not' USING ERRCODE = '22023';
    END IF;
    IF p_plan_code IS NOT NULL AND (p_plan_code !~ '^[a-z][a-z0-9-]*$' OR length(p_plan_code) > 64) THEN
        RAISE EXCEPTION 'Invalid plan code' USING ERRCODE = '22023';
    END IF;
    IF p_at IS NULL THEN
        RAISE EXCEPTION 'A billing operation needs its time' USING ERRCODE = '22023';
    END IF;

    -- One request at a time per account and kind: concurrent requests take the same advisory lock.
    PERFORM pg_advisory_xact_lock(hashtextextended('billing-operation:' || p_account::text || ':' || p_kind, 0));

    SELECT o.id AS oid, o.account_id AS oaccount, o.kind AS okind, o.plan_family AS ofamily, o.status AS ostatus
      INTO v_existing
      FROM billing.billing_operations o
     WHERE o.id = p_operation;
    IF FOUND THEN
        -- The same id for a different request, or an id of another account, is refused with one answer.
        IF v_existing.oaccount = p_account AND v_existing.okind = p_kind AND v_existing.ofamily IS NOT DISTINCT FROM p_plan_code THEN
            RETURN QUERY SELECT 'Existing'::text, v_existing.oid, v_existing.ostatus::text, v_existing.ofamily::text;
        ELSE
            RETURN QUERY SELECT 'IdConflict'::text, NULL::uuid, NULL::text, NULL::text;
        END IF;
        RETURN;
    END IF;

    -- A request of the same kind and plan that is still pending answers a second click: one provider session only.
    SELECT o.id AS oid, o.status AS ostatus, o.plan_family AS ofamily INTO v_existing
      FROM billing.billing_operations o
     WHERE o.account_id = p_account AND o.kind = p_kind AND o.status = 'Pending' AND o.plan_family IS NOT DISTINCT FROM p_plan_code
     ORDER BY o.requested_at, o.id
     LIMIT 1;
    IF FOUND THEN
        RETURN QUERY SELECT 'Existing'::text, v_existing.oid, v_existing.ostatus::text, v_existing.ofamily::text;
        RETURN;
    END IF;

    IF p_kind = 'Checkout' THEN
        -- Only the newest active revision of a self-serve paid family can be bought online.
        SELECT p.id, p.family_key INTO v_plan_id, v_family
          FROM billing.plans p
         WHERE p.family_key = p_plan_code AND p.status = 'Active' AND p.tier = 'Pro'
         ORDER BY p.revision DESC
         LIMIT 1;
        IF NOT FOUND THEN
            RETURN QUERY SELECT 'NotPurchasable'::text, NULL::uuid, NULL::text, NULL::text;
            RETURN;
        END IF;
        -- A subscription already held at the provider is changed in the portal, never by a second checkout.
        IF EXISTS (
            SELECT 1 FROM billing.subscriptions s
             WHERE s.account_id = p_account AND s.workspace_id IS NULL AND s.provider_subscription_id IS NOT NULL
               AND s.status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete')) THEN
            RETURN QUERY SELECT 'AlreadySubscribed'::text, NULL::uuid, NULL::text, NULL::text;
            RETURN;
        END IF;
    ELSIF NOT EXISTS (SELECT 1 FROM billing.billing_customers c WHERE c.account_id = p_account) THEN
        RETURN QUERY SELECT 'NoCustomer'::text, NULL::uuid, NULL::text, NULL::text;
        RETURN;
    END IF;

    INSERT INTO billing.billing_operations (
        id, account_id, origin_workspace_id, requested_by, kind, plan_id, plan_family, status, attempts, requested_at)
    VALUES (p_operation, p_account, p_workspace, p_user, p_kind, v_plan_id, v_family, 'Pending', 0, p_at);

    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (
        gen_random_uuid(), p_account,
        CASE WHEN p_kind = 'Checkout' THEN 'BillingCheckoutRequested' ELSE 'BillingPortalRequested' END,
        p_user,
        CASE WHEN p_kind = 'Checkout'
             THEN 'A checkout of the ' || v_family || ' plan was requested.'
             ELSE 'The billing page of the payment provider was requested.' END,
        p_at);
    RETURN QUERY SELECT 'Accepted'::text, p_operation, 'Pending'::text, v_family;
END;
$$;

REVOKE ALL ON FUNCTION ops.request_billing_operation(uuid, uuid, uuid, uuid, text, text, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.request_billing_operation(uuid, uuid, uuid, uuid, text, text, timestamptz) TO notrelix_app;
