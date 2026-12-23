-- =============================================================================
-- 040_billing_bounded_writes.sql — Billing receipts and provider customers through bounded functions
-- =============================================================================
-- The application login has no INSERT, UPDATE or DELETE on billing.billing_events or billing.billing_customers
-- (021). A verified provider delivery and the provider customer of an account are written by these owner-defined
-- functions instead. Each one takes the facts of one write, validates them, and returns only what the caller needs.
-- Each is granted to the application login only (no worker grant, no PUBLIC).
--
--   ops.record_billing_webhook_receipt  stores one receipt keyed by the provider event id; 'Duplicate' on a replay.
--                                       Scope-free on purpose: the webhook is anonymous and the receipt holds no
--                                       tenant data.
--   ops.find_billing_customer           reads the stored provider customer reference of one account; only inside
--                                       the account's own request scope
--   ops.store_billing_customer          stores the provider customer reference of one account, once; only inside
--                                       the account's own request scope
-- =============================================================================

-- Inserts one receipt. A provider event id already stored changes nothing and answers 'Duplicate'; a concurrent
-- delivery of the same id waits on the unique index and then answers 'Duplicate' too. A mapped event is stored
-- 'Received'; an unmapped one is kept as 'Unmapped' and 'Ignored', in the same row.
CREATE OR REPLACE FUNCTION ops.record_billing_webhook_receipt(
    p_id uuid,
    p_provider_event_id text,
    p_provider_event_type text,
    p_type text,
    p_status text,
    p_object_id text,
    p_raw_data jsonb,
    p_provider_created_at timestamptz,
    p_received_at timestamptz)
RETURNS text
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
DECLARE
    v_stored uuid;
BEGIN
    IF p_id IS NULL THEN
        RAISE EXCEPTION 'A billing receipt needs its id' USING ERRCODE = '22023';
    END IF;
    IF p_provider_event_id IS NULL OR length(p_provider_event_id) = 0 OR length(p_provider_event_id) > 256 THEN
        RAISE EXCEPTION 'Invalid provider event id' USING ERRCODE = '22023';
    END IF;
    IF p_provider_event_type IS NULL OR length(p_provider_event_type) = 0 OR length(p_provider_event_type) > 100 THEN
        RAISE EXCEPTION 'Invalid provider event type' USING ERRCODE = '22023';
    END IF;
    IF p_type IS NULL OR p_type NOT IN
        ('SubscriptionCreated', 'SubscriptionUpdated', 'SubscriptionDeleted', 'InvoicePaid', 'InvoicePaymentFailed',
         'PaymentMethodsChanged', 'InvoiceFinalized', 'InvoiceVoided', 'InvoiceUncollectible', 'Unmapped') THEN
        RAISE EXCEPTION 'Unknown billing event type' USING ERRCODE = '22023';
    END IF;
    IF p_status IS NULL OR p_status NOT IN ('Received', 'Ignored') OR (p_status = 'Ignored') <> (p_type = 'Unmapped') THEN
        RAISE EXCEPTION 'A billing receipt is Received when mapped and Ignored when unmapped' USING ERRCODE = '22023';
    END IF;
    IF p_object_id IS NOT NULL AND length(p_object_id) > 255 THEN
        RAISE EXCEPTION 'Invalid billing object id' USING ERRCODE = '22023';
    END IF;
    IF p_raw_data IS NULL THEN
        RAISE EXCEPTION 'A billing receipt keeps its payload' USING ERRCODE = '22023';
    END IF;
    IF p_provider_created_at IS NULL OR p_received_at IS NULL THEN
        RAISE EXCEPTION 'A billing receipt needs its times' USING ERRCODE = '22023';
    END IF;

    INSERT INTO billing.billing_events (
        id, provider_event_id, provider_event_type, type, status, object_id, raw_data, provider_created_at,
        received_at, error, created_at, created_by, updated_at, updated_by, version)
    VALUES (
        p_id, p_provider_event_id, p_provider_event_type, p_type, p_status, NULLIF(p_object_id, ''), p_raw_data,
        p_provider_created_at, p_received_at, NULL, p_received_at, NULL,
        CASE WHEN p_status = 'Ignored' THEN p_received_at END, NULL, 1)
    ON CONFLICT (provider_event_id) DO NOTHING
    RETURNING id INTO v_stored;

    IF v_stored IS NULL THEN
        RETURN 'Duplicate';
    END IF;
    RETURN 'Stored';
END;
$$;

-- Reads the account and its stored provider customer. No row means the account does not exist; a row with a NULL
-- reference means the account has no provider customer yet. Reads one account only, and never writes. Raises
-- 42501 unless the request scope names p_account, so a missing account and another account look the same.
CREATE OR REPLACE FUNCTION ops.find_billing_customer(p_account uuid)
RETURNS TABLE (account_exists boolean, provider_customer_id text)
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, account, billing, pg_temp
AS $$
BEGIN
    IF p_account IS NULL THEN
        RAISE EXCEPTION 'An account id is required' USING ERRCODE = '22023';
    END IF;
    -- The request scope must name this account. Absent or other-account scopes get the same error, so the
    -- existence of another account is never disclosed.
    IF p_account IS DISTINCT FROM ops.current_account_id() THEN
        RAISE EXCEPTION 'Billing customer access denied for the current scope' USING ERRCODE = '42501';
    END IF;

    RETURN QUERY
        SELECT true, c.provider_customer_id::text
          FROM account.accounts a
          LEFT JOIN billing.billing_customers c ON c.account_id = a.id
         WHERE a.id = p_account;
    IF NOT FOUND THEN
        RETURN QUERY SELECT false, NULL::text;
    END IF;
END;
$$;

-- Stores the provider customer reference of an account, once. The first caller inserts the row and the admin audit
-- entry in the same statement and gets created = true; a later or concurrent caller gets the stored reference back
-- with created = false and writes nothing. Raises 42501 unless the request scope names p_account; an unknown account
-- in that scope raises P0002 and writes nothing.
CREATE OR REPLACE FUNCTION ops.store_billing_customer(
    p_account uuid,
    p_provider_customer_id text,
    p_at timestamptz)
RETURNS TABLE (provider_customer_id text, created boolean)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, account, billing, pg_temp
AS $$
BEGIN
    IF p_account IS NULL THEN
        RAISE EXCEPTION 'An account id is required' USING ERRCODE = '22023';
    END IF;
    -- The request scope must name this account. Absent or other-account scopes get the same error, so the
    -- existence of another account is never disclosed.
    IF p_account IS DISTINCT FROM ops.current_account_id() THEN
        RAISE EXCEPTION 'Billing customer access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF p_provider_customer_id IS NULL OR length(p_provider_customer_id) = 0 OR length(p_provider_customer_id) > 255 THEN
        RAISE EXCEPTION 'Invalid provider customer reference' USING ERRCODE = '22023';
    END IF;
    IF p_at IS NULL THEN
        RAISE EXCEPTION 'A billing customer needs its time' USING ERRCODE = '22023';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM account.accounts a WHERE a.id = p_account) THEN
        RAISE EXCEPTION 'Account not found' USING ERRCODE = 'P0002';
    END IF;

    INSERT INTO billing.billing_customers (
        id, account_id, provider_customer_id, status, created_at, created_by, updated_at, updated_by, version)
    VALUES (gen_random_uuid(), p_account, p_provider_customer_id, 'Active', p_at, NULL, NULL, NULL, 1)
    ON CONFLICT (account_id) DO NOTHING;

    IF FOUND THEN
        INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
        VALUES (gen_random_uuid(), p_account, 'BillingCustomerCreated', NULL,
                'A payment customer was created for this account.', p_at);
        RETURN QUERY SELECT p_provider_customer_id, true;
    ELSE
        RETURN QUERY
            SELECT c.provider_customer_id::text, false
              FROM billing.billing_customers c
             WHERE c.account_id = p_account;
    END IF;
END;
$$;

REVOKE ALL ON FUNCTION ops.record_billing_webhook_receipt(
    uuid, text, text, text, text, text, jsonb, timestamptz, timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.find_billing_customer(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.store_billing_customer(uuid, text, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.record_billing_webhook_receipt(
    uuid, text, text, text, text, text, jsonb, timestamptz, timestamptz) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.find_billing_customer(uuid) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.store_billing_customer(uuid, text, timestamptz) TO notrelix_app;
