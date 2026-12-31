-- =============================================================================
-- 063_billing_plan_change_operations.sql — A move to a lower plan at the period end, or its withdrawal, through one bounded function
-- =============================================================================
-- As in 052 the request only stores an operation and a worker makes the provider call; the subscription records the scheduled
-- change once the provider confirmed it. The application login has no write on either table.
--
--   ops.request_billing_plan_change_operation  Outcomes: Accepted, Existing, IdConflict, Unchanged, ChangePending, StaleVersion,
--                                              SubscriptionNotManaged, SubscriptionEnding, NotALowerPlan.
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.request_billing_plan_change_operation(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_operation uuid,
    p_kind text,
    p_plan_code text,
    p_expected_version bigint,
    p_at timestamptz)
RETURNS TABLE (outcome text, operation_id uuid, status text)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
DECLARE
    v_existing record;
    v_subscription record;
    v_target_id uuid;
    v_target_name text;
    v_family text := lower(btrim(p_plan_code));
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL OR p_operation IS NULL OR p_expected_version IS NULL OR p_at IS NULL THEN
        RAISE EXCEPTION 'A plan change needs its account, workspace, person, id, version and time' USING ERRCODE = '22023';
    END IF;
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RAISE EXCEPTION 'Billing operation access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Billing operation access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF p_kind IS NULL OR p_kind NOT IN ('PlanDowngrade', 'PlanDowngradeCancel')
       OR (p_kind = 'PlanDowngrade' AND coalesce(v_family, '') = '') THEN
        RAISE EXCEPTION 'Unknown billing operation kind' USING ERRCODE = '22023';
    END IF;

    -- The same lock as a cancel or a resume, so the two never decide at once.
    PERFORM pg_advisory_xact_lock(hashtextextended('billing-operation:' || p_account::text || ':Subscription', 0));

    SELECT o.account_id AS oaccount, o.kind AS okind, o.plan_family AS ofamily, o.status AS ostatus
      INTO v_existing
      FROM billing.billing_operations o
     WHERE o.id = p_operation;
    IF FOUND THEN
        IF v_existing.oaccount = p_account AND v_existing.okind = p_kind
           AND (p_kind <> 'PlanDowngrade' OR v_existing.ofamily = v_family) THEN
            RETURN QUERY SELECT 'Existing'::text, p_operation, v_existing.ostatus::text;
        ELSE
            RETURN QUERY SELECT 'IdConflict'::text, NULL::uuid, NULL::text;
        END IF;
        RETURN;
    END IF;

    -- A plan change is scheduled from an Active subscription the provider bills; it is withdrawn from a PastDue one too.
    SELECT s.id AS sid, s.version AS sversion, s.cancel_at_period_end AS scancel, s.scheduled_plan_id AS splan,
           p.family_key AS sfamily, p.price_amount AS sprice, s.tier AS stier, sp.family_key AS sscheduled
      INTO v_subscription
      FROM billing.subscriptions s
      JOIN billing.plans p ON p.id = s.plan_id
      LEFT JOIN billing.plans sp ON sp.id = s.scheduled_plan_id
     WHERE s.account_id = p_account AND s.workspace_id IS NULL
       AND s.provider_subscription_id IS NOT NULL
       AND (s.status = 'Active' AND s.current_period_end > p_at
            OR s.status = 'PastDue' AND p_kind = 'PlanDowngradeCancel');
    IF NOT FOUND THEN
        RETURN QUERY SELECT 'SubscriptionNotManaged'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;

    -- One change of the subscription at a time: a request whose result is not known yet is waited for (one hour, as in 052).
    SELECT o.id AS oid, o.kind AS okind, o.plan_family AS ofamily, o.status AS ostatus
      INTO v_existing
      FROM billing.billing_operations o
     WHERE o.account_id = p_account AND o.subscription_id = v_subscription.sid
       AND o.kind IN ('SubscriptionCancel', 'SubscriptionResume', 'PlanDowngrade', 'PlanDowngradeCancel')
       AND (o.status = 'Pending'
            OR (o.status = 'Unknown' AND o.kind IN ('PlanDowngrade', 'PlanDowngradeCancel')
                AND o.requested_at > p_at - interval '1 hour'))
     ORDER BY o.requested_at DESC, o.id
     LIMIT 1;
    IF FOUND THEN
        IF v_existing.okind = p_kind AND (p_kind <> 'PlanDowngrade' OR v_existing.ofamily = v_family) THEN
            RETURN QUERY SELECT 'Existing'::text, v_existing.oid, v_existing.ostatus::text;
        ELSE
            RETURN QUERY SELECT 'ChangePending'::text, NULL::uuid, NULL::text;
        END IF;
        RETURN;
    END IF;

    IF (p_kind = 'PlanDowngradeCancel' AND v_subscription.splan IS NULL)
       OR (p_kind = 'PlanDowngrade' AND v_subscription.sscheduled = v_family) THEN
        RETURN QUERY SELECT 'Unchanged'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;
    IF p_kind = 'PlanDowngrade' AND v_subscription.scancel THEN
        RETURN QUERY SELECT 'SubscriptionEnding'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;
    IF v_subscription.sversion <> p_expected_version THEN
        RETURN QUERY SELECT 'StaleVersion'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;

    -- A lower plan is a paid self-serve one: a lower tier, or a lower price on the same tier.
    IF p_kind = 'PlanDowngrade' THEN
        SELECT p.id, p.name
          INTO v_target_id, v_target_name
          FROM billing.plans p
         WHERE p.family_key = v_family AND p.status = 'Active'
           AND p.price_amount > 0 AND p.family_key NOT IN ('free', 'enterprise', v_subscription.sfamily)
           AND (CASE p.tier WHEN 'Free' THEN 0 WHEN 'Pro' THEN 1 ELSE 2 END
                  < CASE v_subscription.stier WHEN 'Free' THEN 0 WHEN 'Pro' THEN 1 ELSE 2 END
                OR (p.tier = v_subscription.stier AND p.price_amount < v_subscription.sprice))
         ORDER BY p.revision DESC
         LIMIT 1;
        IF NOT FOUND THEN
            RETURN QUERY SELECT 'NotALowerPlan'::text, NULL::uuid, NULL::text;
            RETURN;
        END IF;
    END IF;

    INSERT INTO billing.billing_operations (
        id, account_id, origin_workspace_id, requested_by, kind, plan_id, plan_family, subscription_id, status, attempts, requested_at)
    VALUES (p_operation, p_account, p_workspace, p_user, p_kind,
            v_target_id,
            CASE WHEN p_kind = 'PlanDowngrade' THEN v_family END,
            v_subscription.sid, 'Pending', 0, p_at);

    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (
        gen_random_uuid(), p_account,
        CASE WHEN p_kind = 'PlanDowngrade' THEN 'BillingDowngradeRequested' ELSE 'BillingDowngradeCancelRequested' END,
        p_user,
        CASE WHEN p_kind = 'PlanDowngrade'
             THEN 'A move to the ' || v_target_name || ' plan at the end of the period was requested.'
             ELSE 'Cancelling the scheduled move to a lower plan was requested.' END,
        p_at);

    RETURN QUERY SELECT 'Accepted'::text, p_operation, 'Pending'::text;
END;
$$;

REVOKE ALL ON FUNCTION ops.request_billing_plan_change_operation(uuid, uuid, uuid, uuid, text, text, bigint, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.request_billing_plan_change_operation(uuid, uuid, uuid, uuid, text, text, bigint, timestamptz) TO notrelix_app;
