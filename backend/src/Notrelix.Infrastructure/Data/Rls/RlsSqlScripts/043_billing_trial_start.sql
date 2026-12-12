-- =============================================================================
-- 043_billing_trial_start.sql — A trial is started through one bounded function
-- =============================================================================
-- An account starts a 14-day trial of a paid plan. The application login has no INSERT or UPDATE on billing.subscriptions
-- (027): the plan of an account is the operator's to change, and a trial is the one tenant-started move. It is written by
-- ops.start_billing_trial, which takes the facts of one start, checks them against the request scope and the catalog row, and
-- returns only the outcome.
--
--   ops.start_billing_trial  moves the account's open Free subscription to Trialing on the plan (or creates the subscription when
--                            the account has none), records the plan family in trialed_plan_families, and audits the change.
--                            One trial per account per plan family. Outcomes: Started, AlreadyTrialing (a repeat of the running
--                            trial), TrialUsed, NotEligible (a paid or provider-owned subscription).
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.start_billing_trial(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_plan_id uuid,
    p_plan_family text,
    p_trial_days integer,
    p_at timestamptz)
RETURNS TABLE (outcome text, trial_ends_at timestamptz)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, account, pg_temp
AS $$
DECLARE
    v_open record;
    v_plan_tier text;
    v_used text[];
    v_end timestamptz;
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL OR p_plan_id IS NULL THEN
        RAISE EXCEPTION 'A trial start needs its account, workspace, person and plan' USING ERRCODE = '22023';
    END IF;
    -- The request scope must name this account and this person. Another account or person, and no scope at all, get the same
    -- error, so nothing about another account is disclosed.
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RAISE EXCEPTION 'Trial access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Trial access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF p_plan_family IS NULL OR p_plan_family !~ '^[a-z][a-z0-9-]*$' OR length(p_plan_family) > 64 THEN
        RAISE EXCEPTION 'Invalid plan family' USING ERRCODE = '22023';
    END IF;
    IF p_at IS NULL OR p_trial_days IS NULL OR p_trial_days < 1 OR p_trial_days > 90 THEN
        RAISE EXCEPTION 'A trial needs its time and a length of 1 to 90 days' USING ERRCODE = '22023';
    END IF;

    -- Only an active, self-serve paid revision of the named family can be trialed.
    SELECT p.tier INTO v_plan_tier
      FROM billing.plans p
     WHERE p.id = p_plan_id AND p.family_key = p_plan_family AND p.status = 'Active' AND p.tier = 'Pro';
    IF NOT FOUND THEN
        RAISE EXCEPTION 'This plan has no trial' USING ERRCODE = '22023';
    END IF;

    -- One start at a time per account: concurrent starts take the same advisory lock.
    PERFORM pg_advisory_xact_lock(hashtextextended('billing-trial:' || p_account::text, 0));

    SELECT s.id AS sid, s.status AS sstatus, s.tier AS stier, s.plan_id AS splan, s.provider_subscription_id AS sprovider,
           s.current_period_end AS send
      INTO v_open
      FROM billing.subscriptions s
     WHERE s.account_id = p_account AND s.workspace_id IS NULL
       AND s.status IN ('Trialing', 'Active', 'PastDue', 'Unpaid', 'Incomplete')
     FOR UPDATE;

    IF FOUND THEN
        IF v_open.sstatus = 'Trialing' THEN
            IF EXISTS (SELECT 1 FROM billing.plans pl WHERE pl.id = v_open.splan AND pl.family_key = p_plan_family) THEN
                RETURN QUERY SELECT 'AlreadyTrialing'::text, v_open.send;
            ELSE
                RETURN QUERY SELECT 'NotEligible'::text, NULL::timestamptz;
            END IF;
            RETURN;
        END IF;
        IF v_open.sstatus <> 'Active' OR v_open.stier <> 'Free' OR v_open.sprovider IS NOT NULL THEN
            RETURN QUERY SELECT 'NotEligible'::text, NULL::timestamptz;
            RETURN;
        END IF;
    END IF;

    -- Every subscription row of the account counts: a trial used before an expiry or a cancellation is still used.
    SELECT COALESCE(array_agg(DISTINCT f), ARRAY[]::text[]) INTO v_used
      FROM billing.subscriptions s, LATERAL unnest(s.trialed_plan_families) AS f
     WHERE s.account_id = p_account AND s.workspace_id IS NULL;
    IF p_plan_family = ANY (v_used) THEN
        RETURN QUERY SELECT 'TrialUsed'::text, NULL::timestamptz;
        RETURN;
    END IF;

    v_end := p_at + make_interval(days => p_trial_days);
    IF v_open.sid IS NOT NULL THEN
        UPDATE billing.subscriptions
           SET status = 'Trialing', plan_id = p_plan_id, tier = v_plan_tier,
               current_period_start = p_at, current_period_end = v_end, cancel_at_period_end = false, past_due_since = NULL,
               trialed_plan_families = v_used || p_plan_family,
               updated_at = p_at, updated_by = p_user, version = version + 1
         WHERE id = v_open.sid;
    ELSE
        INSERT INTO billing.subscriptions (
            id, account_id, workspace_id, plan_id, status, tier, current_period_start, current_period_end,
            cancel_at_period_end, trialed_plan_families, created_at, created_by, updated_at, updated_by, version)
        VALUES (
            gen_random_uuid(), p_account, NULL, p_plan_id, 'Trialing', v_plan_tier, p_at, v_end,
            false, v_used || p_plan_family, p_at, p_user, NULL, NULL, 1);
    END IF;

    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (gen_random_uuid(), p_account, 'BillingSubscriptionChanged', p_user,
            'A ' || p_trial_days || '-day trial of the ' || p_plan_family || ' plan was started.', p_at);

    RETURN QUERY SELECT 'Started'::text, v_end;
END;
$$;

REVOKE ALL ON FUNCTION ops.start_billing_trial(uuid, uuid, uuid, uuid, text, integer, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.start_billing_trial(uuid, uuid, uuid, uuid, text, integer, timestamptz) TO notrelix_app;
