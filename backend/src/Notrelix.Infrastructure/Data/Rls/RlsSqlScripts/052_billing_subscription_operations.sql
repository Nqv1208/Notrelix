-- =============================================================================
-- 052_billing_subscription_operations.sql — A request to end or to keep the subscription, written through one bounded function
-- =============================================================================
-- A billing manager asks to end the paid subscription when its period ends, or takes that back. As in 044 and 051 the request
-- only stores an operation and a worker makes the provider call; the subscription itself changes when the provider reports it.
-- The application login has no write on billing.billing_operations or billing.subscriptions, so this function is the only way in:
-- it checks the request scope, finds the account's own open subscription, stores at most one request that has no known result,
-- and writes the audit row in the same statement.
--
--   ops.request_billing_subscription_operation  Outcomes: Accepted, Existing, IdConflict, Unchanged, ChangePending, StaleVersion,
--                                               SubscriptionNotManaged.
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.request_billing_subscription_operation(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_operation uuid,
    p_kind text,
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
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL OR p_operation IS NULL OR p_expected_version IS NULL OR p_at IS NULL THEN
        RAISE EXCEPTION 'A subscription operation needs its account, workspace, person, id, version and time' USING ERRCODE = '22023';
    END IF;
    -- The request scope must name this account and this person. Another account or person, and no scope at all, get the same
    -- error, so nothing about another account is disclosed.
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RAISE EXCEPTION 'Billing operation access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Billing operation access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF p_kind IS NULL OR p_kind NOT IN ('SubscriptionCancel', 'SubscriptionResume') THEN
        RAISE EXCEPTION 'Unknown billing operation kind' USING ERRCODE = '22023';
    END IF;

    -- One request at a time per account: a cancel and a resume that race each other are decided one after the other.
    PERFORM pg_advisory_xact_lock(hashtextextended('billing-operation:' || p_account::text || ':Subscription', 0));

    SELECT o.id AS oid, o.account_id AS oaccount, o.kind AS okind, o.status AS ostatus
      INTO v_existing
      FROM billing.billing_operations o
     WHERE o.id = p_operation;
    IF FOUND THEN
        -- The same id for a different request, or an id of another account, is refused with one answer.
        IF v_existing.oaccount = p_account AND v_existing.okind = p_kind THEN
            RETURN QUERY SELECT 'Existing'::text, v_existing.oid, v_existing.ostatus::text;
        ELSE
            RETURN QUERY SELECT 'IdConflict'::text, NULL::uuid, NULL::text;
        END IF;
        RETURN;
    END IF;

    -- Only a subscription the provider bills can be ended or kept here, only from the states SubscriptionStatusTransitions
    -- .CanScheduleCancellation names, and only before its period is over.
    SELECT s.id AS sid, s.version AS sversion, s.cancel_at_period_end AS scancel, s.cancellation_changed_at AS schanged
      INTO v_subscription
      FROM billing.subscriptions s
     WHERE s.account_id = p_account AND s.workspace_id IS NULL
       AND s.provider_subscription_id IS NOT NULL
       AND s.status IN ('Active', 'PastDue')
       AND (s.current_period_end > p_at OR s.status = 'PastDue');
    IF NOT FOUND THEN
        RETURN QUERY SELECT 'SubscriptionNotManaged'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;

    -- The latest request that has no known result yet. The rule is BillingOperation.AwaitsCancellationChange, with the same one
    -- hour. A second click gets that request; the opposite request waits for it, so the provider never gets two opposite changes
    -- whose order nobody knows.
    SELECT o.id AS oid, o.kind AS okind, o.status AS ostatus INTO v_existing
      FROM billing.billing_operations o
     WHERE o.account_id = p_account AND o.subscription_id = v_subscription.sid
       AND o.kind IN ('SubscriptionCancel', 'SubscriptionResume')
       AND (o.status = 'Pending'
            OR (o.status IN ('Unknown', 'Succeeded')
                AND o.requested_at > p_at - interval '1 hour'
                AND v_subscription.scancel <> (o.kind = 'SubscriptionCancel')
                AND (v_subscription.schanged IS NULL OR v_subscription.schanged < o.requested_at)))
     ORDER BY o.requested_at DESC, o.id
     LIMIT 1;
    IF FOUND THEN
        IF v_existing.okind = p_kind THEN
            RETURN QUERY SELECT 'Existing'::text, v_existing.oid, v_existing.ostatus::text;
        ELSE
            RETURN QUERY SELECT 'ChangePending'::text, NULL::uuid, NULL::text;
        END IF;
        RETURN;
    END IF;

    -- A move to a lower plan without a known result is waited for too: its schedule is not recorded yet, and the provider refuses
    -- the cancel flag while a schedule it was not told to release holds the subscription.
    IF EXISTS (SELECT 1 FROM billing.billing_operations o
                WHERE o.account_id = p_account AND o.subscription_id = v_subscription.sid
                  AND o.kind IN ('PlanDowngrade', 'PlanDowngradeCancel')
                  AND (o.status = 'Pending' OR (o.status = 'Unknown' AND o.requested_at > p_at - interval '1 hour'))) THEN
        RETURN QUERY SELECT 'ChangePending'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;

    -- Already as asked: nothing is stored and nothing is asked of the provider, whatever version the page was on.
    IF v_subscription.scancel = (p_kind = 'SubscriptionCancel') THEN
        RETURN QUERY SELECT 'Unchanged'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;
    IF v_subscription.sversion <> p_expected_version THEN
        RETURN QUERY SELECT 'StaleVersion'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;

    INSERT INTO billing.billing_operations (
        id, account_id, origin_workspace_id, requested_by, kind, subscription_id, status, attempts, requested_at)
    VALUES (p_operation, p_account, p_workspace, p_user, p_kind, v_subscription.sid, 'Pending', 0, p_at);

    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (
        gen_random_uuid(), p_account,
        CASE WHEN p_kind = 'SubscriptionCancel' THEN 'BillingCancellationRequested' ELSE 'BillingResumeRequested' END,
        p_user,
        CASE WHEN p_kind = 'SubscriptionCancel'
             THEN 'The end of the subscription at the end of its period was requested.'
             ELSE 'Keeping the subscription, whose end was scheduled, was requested.' END,
        p_at);

    RETURN QUERY SELECT 'Accepted'::text, p_operation, 'Pending'::text;
END;
$$;

REVOKE ALL ON FUNCTION ops.request_billing_subscription_operation(uuid, uuid, uuid, uuid, text, bigint, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.request_billing_subscription_operation(uuid, uuid, uuid, uuid, text, bigint, timestamptz) TO notrelix_app;
