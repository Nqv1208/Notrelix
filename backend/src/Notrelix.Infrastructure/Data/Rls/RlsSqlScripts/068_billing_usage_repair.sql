-- =============================================================================
-- 068_billing_usage_repair.sql — Correcting metered usage and repairing totals, always by appending
-- =============================================================================
--   ops.billing_repair_usage        Sets each monthly total to the sum of its ledger rows, and each workspace's rule
--                                   capacity to the number of rules that hold a slot (an adjustment row is appended for
--                                   the difference). No ledger row is changed or removed. One row per difference found.
--                                   Run by the worker on its schedule, and for the operator through operators.*.
--   operators.billing_correct_usage Appends the row that brings one accepted fact to the corrected quantity and moves its
--                                   month's total. Outcomes: Corrected, Repeated, Unchanged, NotFound, OperationUsed.
-- Both take the account's capacity lock (the key BillingUsageReader takes), so two repairs never add the same difference.
-- A database that is still being upgraded has no period_start column yet; until it does none of this exists.
-- =============================================================================

DO $do$
BEGIN
    IF NOT ops.column_exists('billing', 'feature_usage_ledger', 'period_start') THEN
        RETURN;
    END IF;

    EXECUTE $fn$
    CREATE OR REPLACE FUNCTION ops.billing_account_lock(p_account uuid)
    RETURNS void
    LANGUAGE sql
    VOLATILE
    SET search_path = pg_catalog, pg_temp
    AS $body$
        SELECT pg_advisory_xact_lock(
            ('x' || substr(encode(sha256(convert_to('billing.capacity-admission:' || replace(p_account::text, '-', ''), 'UTF8')), 'hex'), 1, 16))::bit(64)::bigint);
    $body$
    $fn$;

    EXECUTE $fn$
    CREATE OR REPLACE FUNCTION ops.billing_repair_usage(p_account uuid, p_at timestamptz)
    RETURNS TABLE (workspace_id uuid, metric text, period_start timestamptz, stored numeric, expected numeric)
    LANGUAGE plpgsql
    VOLATILE
    SECURITY DEFINER
    SET search_path = pg_catalog, ops, pg_temp
    AS $body$
    #variable_conflict use_column
    BEGIN
        PERFORM ops.billing_account_lock(p_account);

        -- Monthly totals from the ledger. The total moves by the difference, so a fact counted meanwhile is kept.
        RETURN QUERY
        WITH facts AS (
            SELECT l.workspace_id, l.feature_code AS metric, l.period_start, SUM(l.delta) AS expected
              FROM billing.feature_usage_ledger l
             WHERE l.account_id = p_account AND l.period_start IS NOT NULL
             GROUP BY l.workspace_id, l.feature_code, l.period_start),
        totals AS (
            SELECT u.workspace_id, u.metric_key::text AS metric, u.period_start, u.current_value::numeric AS stored
              FROM billing.usage_metrics u
             WHERE u.account_id = p_account AND u.period_start IS NOT NULL),
        drift AS (
            SELECT COALESCE(f.workspace_id, t.workspace_id) AS workspace_id, COALESCE(f.metric, t.metric) AS metric,
                   COALESCE(f.period_start, t.period_start) AS period_start,
                   COALESCE(t.stored, 0) AS stored, COALESCE(f.expected, 0) AS expected
              FROM facts f
              FULL JOIN totals t ON t.workspace_id = f.workspace_id AND t.metric = f.metric AND t.period_start = f.period_start
             WHERE COALESCE(t.stored, 0) <> COALESCE(f.expected, 0)),
        written AS (
            INSERT INTO billing.usage_metrics AS total
                (id, account_id, workspace_id, metric_key, current_value, period_start, period_end, version, created_at)
            SELECT gen_random_uuid(), p_account, d.workspace_id, d.metric, d.expected - d.stored, d.period_start,
                   ((d.period_start AT TIME ZONE 'UTC') + interval '1 month') AT TIME ZONE 'UTC', 0, p_at
              FROM drift d
            ON CONFLICT (workspace_id, metric_key, period_start)
            DO UPDATE SET current_value = total.current_value + EXCLUDED.current_value,
                          version = total.version + 1, updated_at = EXCLUDED.created_at
            RETURNING 1)
        SELECT d.workspace_id, d.metric::text, d.period_start, d.stored, d.expected FROM drift d;

        -- Rule capacity: the rules that hold a slot (as in ops.billing_rule_slot_order) are the truth.
        RETURN QUERY
        WITH slots AS (
            SELECT r.workspace_id, COUNT(*)::numeric AS expected
              FROM automation.automation_rules r
             WHERE r.account_id = p_account AND r.status <> 'Archived' AND r.deleted_at IS NULL
               AND (r.status = 'Active' OR r.disabled_reason IS NOT NULL)
             GROUP BY r.workspace_id),
        ledger AS (
            SELECT l.workspace_id, SUM(l.delta) AS stored
              FROM billing.feature_usage_ledger l
             WHERE l.account_id = p_account AND l.feature_code = 'AUTOMATION_RULE'
             GROUP BY l.workspace_id),
        usage AS (
            SELECT u.workspace_id, u.current_usage AS stored
              FROM billing.workspace_feature_usages u
             WHERE u.account_id = p_account AND u.feature_code = 'AUTOMATION_RULE'),
        compared AS (
            SELECT w.workspace_id, COALESCE(s.expected, 0) AS expected,
                   COALESCE(l.stored, 0) AS in_ledger, COALESCE(u.stored, 0) AS in_usage
              FROM (SELECT workspace_id FROM slots UNION SELECT workspace_id FROM ledger UNION SELECT workspace_id FROM usage) w
              LEFT JOIN slots s USING (workspace_id)
              LEFT JOIN ledger l USING (workspace_id)
              LEFT JOIN usage u USING (workspace_id)),
        drift AS (SELECT * FROM compared c WHERE c.in_ledger <> c.expected OR c.in_usage <> c.expected),
        adjusted AS (
            INSERT INTO billing.feature_usage_ledger
                (id, account_id, workspace_id, feature_code, delta, note, occurred_at)
            SELECT gen_random_uuid(), p_account, d.workspace_id, 'AUTOMATION_RULE', d.expected - d.in_ledger,
                   'capacity-repair', p_at
              FROM drift d WHERE d.in_ledger <> d.expected
            RETURNING 1),
        written AS (
            INSERT INTO billing.workspace_feature_usages AS held
                (id, account_id, workspace_id, feature_code, current_usage, overage_allowed, reset_period, version, created_at)
            SELECT gen_random_uuid(), p_account, d.workspace_id, 'AUTOMATION_RULE', d.expected - d.in_usage, false, 'None', 0, p_at
              FROM drift d WHERE d.in_usage <> d.expected
            ON CONFLICT (account_id, workspace_id, feature_code)
            DO UPDATE SET current_usage = held.current_usage + EXCLUDED.current_usage,
                          version = held.version + 1, updated_at = EXCLUDED.created_at
            RETURNING 1)
        SELECT d.workspace_id, 'AUTOMATION_RULE'::text, NULL::timestamptz,
               CASE WHEN d.in_usage <> d.expected THEN d.in_usage ELSE d.in_ledger END, d.expected
          FROM drift d;
    END;
    $body$
    $fn$;

    REVOKE ALL ON FUNCTION ops.billing_account_lock(uuid) FROM PUBLIC;
    REVOKE ALL ON FUNCTION ops.billing_repair_usage(uuid, timestamptz) FROM PUBLIC;
    GRANT EXECUTE ON FUNCTION ops.billing_repair_usage(uuid, timestamptz) TO notrelix_worker;

    IF NOT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'operators') THEN
        RETURN;
    END IF;

    EXECUTE $fn$
    CREATE OR REPLACE FUNCTION operators.billing_repair_usage(p_account uuid, p_at timestamptz)
    RETURNS TABLE (workspace_id uuid, metric text, period_start timestamptz, stored numeric, expected numeric)
    LANGUAGE sql
    VOLATILE
    SECURITY DEFINER
    SET search_path = pg_catalog, pg_temp
    AS $body$
        SELECT * FROM ops.billing_repair_usage(p_account, p_at);
    $body$
    $fn$;

    EXECUTE $fn$
    CREATE OR REPLACE FUNCTION operators.billing_correct_usage(
        p_account uuid, p_fact uuid, p_quantity integer, p_reason text, p_operation uuid, p_at timestamptz)
    RETURNS TABLE (outcome text, quantity_before integer, quantity_after integer)
    LANGUAGE plpgsql
    VOLATILE
    SECURITY DEFINER
    SET search_path = pg_catalog, ops, pg_temp
    AS $body$
    #variable_conflict use_column
    DECLARE
        v_fact billing.feature_usage_ledger%ROWTYPE;
        v_reference text := 'usage-correction:' || p_fact;
        v_net numeric;
        v_done billing.feature_usage_ledger%ROWTYPE;
        v_after numeric;
    BEGIN
        PERFORM ops.billing_account_lock(p_account);

        SELECT * INTO v_fact FROM billing.feature_usage_ledger l
         WHERE l.logical_operation_id = p_fact AND l.account_id = p_account
           AND l.period_start IS NOT NULL AND l.reference_resource IS NULL;
        IF NOT FOUND OR p_quantity < 0 THEN
            RETURN QUERY SELECT 'NotFound'::text, 0, 0;
            RETURN;
        END IF;

        SELECT COALESCE(SUM(l.delta), 0) INTO v_net FROM billing.feature_usage_ledger l
         WHERE l.account_id = p_account AND l.reference_resource = v_reference;
        v_net := v_net + v_fact.delta;

        -- A known operation id is a repeat only of the same correction of the same fact.
        SELECT * INTO v_done FROM billing.feature_usage_ledger l WHERE l.logical_operation_id = p_operation;
        IF FOUND THEN
            IF v_done.account_id = p_account AND v_done.reference_resource = v_reference THEN
                SELECT v_fact.delta + COALESCE(SUM(l.delta), 0) INTO v_after FROM billing.feature_usage_ledger l
                 WHERE l.account_id = p_account AND l.reference_resource = v_reference AND l.occurred_at <= v_done.occurred_at;
                IF v_after = p_quantity THEN
                    RETURN QUERY SELECT 'Repeated'::text, (v_after - v_done.delta)::integer, v_after::integer;
                    RETURN;
                END IF;
            END IF;
            RETURN QUERY SELECT 'OperationUsed'::text, 0, 0;
            RETURN;
        END IF;

        IF v_net = p_quantity THEN
            RETURN QUERY SELECT 'Unchanged'::text, v_net::integer, p_quantity;
            RETURN;
        END IF;

        INSERT INTO billing.feature_usage_ledger
            (id, account_id, workspace_id, feature_code, delta, logical_operation_id, reference_resource, note,
             occurred_at, period_start)
        VALUES (gen_random_uuid(), p_account, v_fact.workspace_id, v_fact.feature_code, p_quantity - v_net, p_operation,
                v_reference, left(p_reason, 1000), p_at, v_fact.period_start);
        UPDATE billing.usage_metrics u
           SET current_value = u.current_value + (p_quantity - v_net)::integer, version = u.version + 1, updated_at = p_at
         WHERE u.workspace_id = v_fact.workspace_id AND u.metric_key = v_fact.feature_code
           AND u.period_start = v_fact.period_start;
        RETURN QUERY SELECT 'Corrected'::text, v_net::integer, p_quantity;
    END;
    $body$
    $fn$;

    REVOKE ALL ON FUNCTION operators.billing_repair_usage(uuid, timestamptz) FROM PUBLIC;
    REVOKE ALL ON FUNCTION operators.billing_correct_usage(uuid, uuid, integer, text, uuid, timestamptz) FROM PUBLIC;
    GRANT EXECUTE ON FUNCTION operators.billing_repair_usage(uuid, timestamptz) TO notrelix_operator;
    GRANT EXECUTE ON FUNCTION operators.billing_correct_usage(uuid, uuid, integer, text, uuid, timestamptz) TO notrelix_operator;
END $do$;
