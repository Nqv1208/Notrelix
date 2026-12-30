-- =============================================================================
-- 050_billing_payment_methods.sql — Payment methods read and written through bounded functions
-- =============================================================================
-- A payment method holds the provider's reference and the safe facts about a card (brand, last 4, expiry); nothing else about
-- the card ever reaches the database. The application login has no INSERT, UPDATE or DELETE on billing.payment_methods (021),
-- and the table's policy stays the workspace rule. A method belongs to the account, not to one workspace, so the list is read
-- by a function that checks the caller's access to the workspace it is asked through and returns the account's methods.
--
--   ops.list_payment_methods         the account's methods that are not removed, default first
--   ops.record_payment_method        stores a method the provider confirmed; the first method of an account becomes its default;
--                                    a repeat of the same provider method returns the stored row (created = false), and makes it
--                                    the default when the account has none (the provider's own event may have stored it first)
--   ops.set_default_payment_method   makes one method the account's only default in one commit (Set, AlreadyDefault, NotFound,
--                                    Conflict when the caller's expected version is stale)
--   ops.remove_payment_method        marks a method Removed (the row stays as history); refuses the last method while a paid plan
--                                    is active (LastPaid); a repeat answers AlreadyRemoved; the default moves to the newest other
--
-- Each function checks the request scope the way ops.record_sales_request does: the account and person of the call must be the
-- scope's, and the person must reach the workspace. Another account, another person and no scope at all get the same error. All
-- are granted to the application login only (no worker grant, no PUBLIC). The background login writes the table through the
-- worker policy: the notice worker its notice_key, the event worker declined_at and the cards the provider reports, the latter
-- under the same advisory lock these functions take.
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.list_payment_methods(p_account uuid, p_workspace uuid)
RETURNS TABLE (
    id uuid, brand text, last4 text, expiry_month integer, expiry_year integer, status text,
    is_default boolean, declined_at timestamptz, version bigint, created_at timestamptz)
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL THEN
        RAISE EXCEPTION 'Payment methods need their account and workspace' USING ERRCODE = '22023';
    END IF;
    IF p_account IS DISTINCT FROM ops.current_account_id() OR NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Payment method access denied for the current scope' USING ERRCODE = '42501';
    END IF;

    RETURN QUERY
    SELECT m.id, m.brand::text, m.last4::text, m.expiry_month, m.expiry_year, m.status::text,
           m.is_default, m.declined_at, m.version, m.created_at
      FROM billing.payment_methods m
     WHERE m.account_id = p_account AND m.status <> 'Removed'
     ORDER BY m.is_default DESC, m.created_at, m.id;
END;
$$;

CREATE OR REPLACE FUNCTION ops.record_payment_method(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_provider text,
    p_provider_method_id text,
    p_brand text,
    p_last4 text,
    p_expiry_month integer,
    p_expiry_year integer,
    p_at timestamptz)
RETURNS TABLE (id uuid, created boolean, is_default boolean)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
DECLARE
    v_existing record;
    v_id uuid;
    v_default boolean;
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL THEN
        RAISE EXCEPTION 'A payment method needs its account, workspace and person' USING ERRCODE = '22023';
    END IF;
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RAISE EXCEPTION 'Payment method access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Payment method access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF p_provider IS DISTINCT FROM 'Stripe' THEN
        RAISE EXCEPTION 'Unknown payment provider' USING ERRCODE = '22023';
    END IF;
    IF p_provider_method_id IS NULL OR p_provider_method_id !~ '^pm_[A-Za-z0-9_]{1,250}$' THEN
        RAISE EXCEPTION 'Invalid provider payment method id' USING ERRCODE = '22023';
    END IF;
    IF p_brand IS NULL OR p_brand !~ '^[a-z][a-z_]{0,49}$' OR p_last4 IS NULL OR p_last4 !~ '^[0-9]{4}$' THEN
        RAISE EXCEPTION 'Invalid card facts' USING ERRCODE = '22023';
    END IF;
    IF p_expiry_month IS NULL OR p_expiry_month NOT BETWEEN 1 AND 12 OR p_expiry_year IS NULL OR p_expiry_year NOT BETWEEN 2000 AND 2200 THEN
        RAISE EXCEPTION 'Invalid card expiry' USING ERRCODE = '22023';
    END IF;
    IF p_at IS NULL THEN
        RAISE EXCEPTION 'A payment method needs its time' USING ERRCODE = '22023';
    END IF;

    -- One change at a time per account: concurrent adds and default changes take the same advisory lock.
    PERFORM pg_advisory_xact_lock(hashtextextended('billing-payment-methods:' || p_account::text, 0));

    v_default := NOT EXISTS (
        SELECT 1 FROM billing.payment_methods m WHERE m.account_id = p_account AND m.is_default AND m.status = 'Active');

    SELECT m.id AS mid, m.is_default AS mdefault, m.account_id AS maccount, m.status AS mstatus INTO v_existing
      FROM billing.payment_methods m
     WHERE m.provider = p_provider AND m.provider_method_id = p_provider_method_id;
    IF FOUND THEN
        IF v_existing.maccount IS DISTINCT FROM p_account THEN
            RAISE EXCEPTION 'Payment method access denied for the current scope' USING ERRCODE = '42501';
        END IF;
        IF v_default AND v_existing.mstatus = 'Active' THEN
            UPDATE billing.payment_methods m
               SET is_default = true, updated_at = p_at, updated_by = p_user, version = m.version + 1
             WHERE m.id = v_existing.mid;
            IF NOT v_existing.mdefault THEN
                INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
                VALUES (gen_random_uuid(), p_account, 'BillingPaymentMethodChanged', p_user,
                        'The default payment method was changed.', p_at);
            END IF;
            RETURN QUERY SELECT v_existing.mid, false, true;
            RETURN;
        END IF;
        RETURN QUERY SELECT v_existing.mid, false, v_existing.mdefault;
        RETURN;
    END IF;

    v_id := gen_random_uuid();
    INSERT INTO billing.payment_methods (
        id, account_id, workspace_id, provider, provider_method_id, last4, brand, expiry_month, expiry_year,
        status, is_default, created_at, created_by, updated_at, updated_by, version)
    VALUES (
        v_id, p_account, p_workspace, p_provider, p_provider_method_id, p_last4, p_brand, p_expiry_month, p_expiry_year,
        'Active', v_default, p_at, p_user, NULL, NULL, 1);
    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (gen_random_uuid(), p_account, 'BillingPaymentMethodChanged', p_user,
            'A payment method was added.', p_at);
    RETURN QUERY SELECT v_id, true, v_default;
END;
$$;

CREATE OR REPLACE FUNCTION ops.set_default_payment_method(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_method uuid,
    p_expected_version bigint,
    p_at timestamptz)
RETURNS TABLE (outcome text, provider_method_id text, version bigint)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
DECLARE
    v_row record;
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL OR p_method IS NULL OR p_at IS NULL THEN
        RAISE EXCEPTION 'A default change needs its account, workspace, person, method and time' USING ERRCODE = '22023';
    END IF;
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RAISE EXCEPTION 'Payment method access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Payment method access denied for the current scope' USING ERRCODE = '42501';
    END IF;

    PERFORM pg_advisory_xact_lock(hashtextextended('billing-payment-methods:' || p_account::text, 0));

    SELECT m.id AS mid, m.provider_method_id::text AS mprov, m.is_default AS mdefault, m.version AS mversion INTO v_row
      FROM billing.payment_methods m
     WHERE m.id = p_method AND m.account_id = p_account AND m.status = 'Active'
     FOR UPDATE;
    IF NOT FOUND THEN
        RETURN QUERY SELECT 'NotFound'::text, NULL::text, 0::bigint;
        RETURN;
    END IF;
    -- The same default is a no-op, whatever the version the caller saw.
    IF v_row.mdefault THEN
        RETURN QUERY SELECT 'AlreadyDefault'::text, v_row.mprov, v_row.mversion;
        RETURN;
    END IF;
    IF p_expected_version IS NOT NULL AND p_expected_version <> v_row.mversion THEN
        RETURN QUERY SELECT 'Conflict'::text, NULL::text, v_row.mversion;
        RETURN;
    END IF;

    UPDATE billing.payment_methods m
       SET is_default = false, updated_at = p_at, updated_by = p_user, version = m.version + 1
     WHERE m.account_id = p_account AND m.is_default;
    UPDATE billing.payment_methods m
       SET is_default = true, updated_at = p_at, updated_by = p_user, version = m.version + 1
     WHERE m.id = p_method;

    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (gen_random_uuid(), p_account, 'BillingPaymentMethodChanged', p_user,
            'The default payment method was changed.', p_at);

    RETURN QUERY SELECT 'Set'::text, v_row.mprov, v_row.mversion + 1;
END;
$$;

CREATE OR REPLACE FUNCTION ops.remove_payment_method(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_method uuid,
    p_at timestamptz)
RETURNS TABLE (outcome text, provider_method_id text, new_default_provider_method_id text)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
DECLARE
    v_row record;
    v_next record;
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL OR p_method IS NULL OR p_at IS NULL THEN
        RAISE EXCEPTION 'A removal needs its account, workspace, person, method and time' USING ERRCODE = '22023';
    END IF;
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RAISE EXCEPTION 'Payment method access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Payment method access denied for the current scope' USING ERRCODE = '42501';
    END IF;

    PERFORM pg_advisory_xact_lock(hashtextextended('billing-payment-methods:' || p_account::text, 0));

    SELECT m.id AS mid, m.provider_method_id::text AS mprov, m.status AS mstatus, m.is_default AS mdefault INTO v_row
      FROM billing.payment_methods m
     WHERE m.id = p_method AND m.account_id = p_account
     FOR UPDATE;
    IF NOT FOUND THEN
        RETURN QUERY SELECT 'NotFound'::text, NULL::text, NULL::text;
        RETURN;
    END IF;
    -- A repeat answers with the provider reference again, so a detach that failed the first time can be retried.
    IF v_row.mstatus = 'Removed' THEN
        RETURN QUERY SELECT 'AlreadyRemoved'::text, v_row.mprov, NULL::text;
        RETURN;
    END IF;

    SELECT o.id AS oid, o.provider_method_id::text AS oprov INTO v_next
      FROM billing.payment_methods o
     WHERE o.account_id = p_account AND o.id <> p_method AND o.status = 'Active'
     ORDER BY o.created_at DESC, o.id
     LIMIT 1;

    -- The last method of an account on an active paid plan stays: a charge needs somewhere to go.
    IF v_next.oid IS NULL AND EXISTS (
        SELECT 1 FROM billing.subscriptions s
         WHERE s.account_id = p_account AND s.workspace_id IS NULL
           AND s.status IN ('Active', 'PastDue', 'Unpaid') AND s.tier <> 'Free') THEN
        RETURN QUERY SELECT 'LastPaid'::text, NULL::text, NULL::text;
        RETURN;
    END IF;

    UPDATE billing.payment_methods m
       SET status = 'Removed', is_default = false, updated_at = p_at, updated_by = p_user, version = m.version + 1
     WHERE m.id = p_method;

    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (gen_random_uuid(), p_account, 'BillingPaymentMethodChanged', p_user,
            'A payment method was removed.', p_at);

    IF v_row.mdefault AND v_next.oid IS NOT NULL THEN
        UPDATE billing.payment_methods m
           SET is_default = true, updated_at = p_at, updated_by = p_user, version = m.version + 1
         WHERE m.id = v_next.oid;
        RETURN QUERY SELECT 'Removed'::text, v_row.mprov, v_next.oprov;
        RETURN;
    END IF;

    RETURN QUERY SELECT 'Removed'::text, v_row.mprov, NULL::text;
END;
$$;

REVOKE ALL ON FUNCTION ops.list_payment_methods(uuid, uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.record_payment_method(uuid, uuid, uuid, text, text, text, text, integer, integer, timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.set_default_payment_method(uuid, uuid, uuid, uuid, bigint, timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION ops.remove_payment_method(uuid, uuid, uuid, uuid, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.list_payment_methods(uuid, uuid) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.record_payment_method(uuid, uuid, uuid, text, text, text, text, integer, integer, timestamptz) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.set_default_payment_method(uuid, uuid, uuid, uuid, bigint, timestamptz) TO notrelix_app;
GRANT EXECUTE ON FUNCTION ops.remove_payment_method(uuid, uuid, uuid, uuid, timestamptz) TO notrelix_app;
