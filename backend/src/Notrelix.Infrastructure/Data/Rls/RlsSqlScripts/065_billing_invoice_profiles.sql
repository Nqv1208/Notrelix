-- =============================================================================
-- 065_billing_invoice_profiles.sql — The account's invoice details, written through one bounded function
-- =============================================================================
-- A billing manager keeps the company, tax id, address and billing email the provider prints on invoices. The application
-- login reads its own account's row (the scoped SELECT policy) and has no write on the table: ops.save_invoice_profile checks
-- the request scope, compares the expected version, stores the values and the history row in one statement. The worker login
-- sends an unsent version to the provider and records it in synced_version, the only column it may change.
--
--   ops.save_invoice_profile  Outcomes: Saved, Unchanged (the same values, whatever version the caller saw), StaleVersion.
-- =============================================================================

SELECT ops.apply_scoped_business_policies('billing', 'invoice_profiles', true);

DO $$
DECLARE
    p text;
BEGIN
    IF ops.table_exists('billing', 'invoice_profiles') THEN
        EXECUTE 'REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON billing.invoice_profiles FROM notrelix_app, notrelix_auth';
        FOREACH p IN ARRAY ARRAY['p_app_insert', 'p_app_update', 'p_app_delete', 'p_support_select']
        LOOP
            EXECUTE format('DROP POLICY IF EXISTS %I ON billing.invoice_profiles', p);
        END LOOP;

        EXECUTE 'REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON billing.invoice_profiles FROM notrelix_worker';
        EXECUTE 'GRANT SELECT, UPDATE (synced_version) ON billing.invoice_profiles TO notrelix_worker';
    END IF;
END $$;

CREATE OR REPLACE FUNCTION ops.save_invoice_profile(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_company text,
    p_tax_id text,
    p_address_line text,
    p_city text,
    p_country text,
    p_billing_email text,
    p_expected_version bigint,
    p_at timestamptz)
RETURNS TABLE (outcome text, version bigint)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
DECLARE
    v_current record;
    v_next bigint;
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL OR p_expected_version IS NULL OR p_at IS NULL
       OR coalesce(btrim(p_company), '') = '' OR coalesce(btrim(p_address_line), '') = '' OR coalesce(btrim(p_city), '') = ''
       OR coalesce(btrim(p_billing_email), '') = '' OR coalesce(p_country, '') !~ '^[A-Z]{2}$' THEN
        RAISE EXCEPTION 'Invoice details need their account, workspace, person, values, version and time' USING ERRCODE = '22023';
    END IF;
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id()
       OR NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Invoice details access denied for the current scope' USING ERRCODE = '42501';
    END IF;

    PERFORM pg_advisory_xact_lock(hashtextextended('billing-invoice-profile:' || p_account::text, 0));

    SELECT i.company::text AS company, i.tax_id::text AS tax_id, i.address_line::text AS address_line, i.city::text AS city,
           i.country::text AS country, i.billing_email::text AS billing_email, i.version AS iversion
      INTO v_current
      FROM billing.invoice_profiles i
     WHERE i.account_id = p_account;

    IF FOUND THEN
        IF (v_current.company, v_current.tax_id, v_current.address_line, v_current.city, v_current.country, v_current.billing_email)
           IS NOT DISTINCT FROM (p_company, p_tax_id, p_address_line, p_city, p_country, p_billing_email) THEN
            RETURN QUERY SELECT 'Unchanged'::text, v_current.iversion::bigint;
            RETURN;
        END IF;
        IF v_current.iversion <> p_expected_version THEN
            RETURN QUERY SELECT 'StaleVersion'::text, v_current.iversion::bigint;
            RETURN;
        END IF;
        v_next := v_current.iversion + 1;
        UPDATE billing.invoice_profiles i
           SET company = p_company, tax_id = p_tax_id, address_line = p_address_line, city = p_city, country = p_country,
               billing_email = p_billing_email, version = v_next, updated_at = p_at
         WHERE i.account_id = p_account;
    ELSE
        IF p_expected_version <> 0 THEN
            RETURN QUERY SELECT 'StaleVersion'::text, 0::bigint;
            RETURN;
        END IF;
        v_next := 1;
        INSERT INTO billing.invoice_profiles (
            id, account_id, company, tax_id, address_line, city, country, billing_email, version, updated_at)
        VALUES (gen_random_uuid(), p_account, p_company, p_tax_id, p_address_line, p_city, p_country, p_billing_email, v_next, p_at);
    END IF;

    -- The values are not repeated in the history: the row says who changed the details and when.
    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (gen_random_uuid(), p_account, 'BillingInvoiceProfileChanged', p_user, 'The invoice details were changed.', p_at);

    RETURN QUERY SELECT 'Saved'::text, v_next;
END;
$$;

REVOKE ALL ON FUNCTION ops.save_invoice_profile(uuid, uuid, uuid, text, text, text, text, text, text, bigint, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.save_invoice_profile(uuid, uuid, uuid, text, text, text, text, text, text, bigint, timestamptz) TO notrelix_app;
