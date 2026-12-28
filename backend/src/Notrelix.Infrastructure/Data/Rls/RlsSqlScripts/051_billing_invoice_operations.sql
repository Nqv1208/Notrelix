-- =============================================================================
-- 051_billing_invoice_operations.sql — Payment attempts and document links of an invoice, written through one bounded function
-- =============================================================================
-- A billing manager pays an open invoice, or a reader asks for its document. As in 044 the request only stores an operation and a
-- worker makes the provider call. The application login has no write on billing.billing_operations, so this function is the only
-- way in: it checks the request scope, finds the invoice inside the account, stores at most one attempt, and writes the audit row
-- in the same statement.
--
--   ops.request_billing_invoice_operation  Outcomes: Accepted, Existing, IdConflict, InvoiceNotFound, InvoiceNotPayable.
--                                          An invoice of another account is InvoiceNotFound, like an unknown id.
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.request_billing_invoice_operation(
    p_account uuid,
    p_workspace uuid,
    p_user uuid,
    p_operation uuid,
    p_kind text,
    p_invoice uuid,
    p_at timestamptz)
RETURNS TABLE (outcome text, operation_id uuid, status text)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, billing, pg_temp
AS $$
DECLARE
    v_existing record;
    v_invoice record;
BEGIN
    IF p_account IS NULL OR p_workspace IS NULL OR p_user IS NULL OR p_operation IS NULL OR p_invoice IS NULL OR p_at IS NULL THEN
        RAISE EXCEPTION 'An invoice operation needs its account, workspace, person, id, invoice and time' USING ERRCODE = '22023';
    END IF;
    -- The request scope must name this account and this person. Another account or person, and no scope at all, get the same
    -- error, so nothing about another account is disclosed.
    IF p_account IS DISTINCT FROM ops.current_account_id() OR p_user IS DISTINCT FROM ops.current_user_id() THEN
        RAISE EXCEPTION 'Billing operation access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF NOT ops.has_workspace_access(p_account, p_workspace) THEN
        RAISE EXCEPTION 'Billing operation access denied for the current scope' USING ERRCODE = '42501';
    END IF;
    IF p_kind IS NULL OR p_kind NOT IN ('InvoicePayment', 'InvoiceDocument') THEN
        RAISE EXCEPTION 'Unknown billing operation kind' USING ERRCODE = '22023';
    END IF;

    -- One request at a time per invoice and kind: concurrent clicks take the same advisory lock.
    PERFORM pg_advisory_xact_lock(hashtextextended('billing-operation:' || p_invoice::text || ':' || p_kind, 0));

    SELECT o.id AS oid, o.account_id AS oaccount, o.kind AS okind, o.invoice_id AS oinvoice, o.status AS ostatus
      INTO v_existing
      FROM billing.billing_operations o
     WHERE o.id = p_operation;
    IF FOUND THEN
        -- The same id for a different request, or an id of another account, is refused with one answer.
        IF v_existing.oaccount = p_account AND v_existing.okind = p_kind AND v_existing.oinvoice = p_invoice THEN
            RETURN QUERY SELECT 'Existing'::text, v_existing.oid, v_existing.ostatus::text;
        ELSE
            RETURN QUERY SELECT 'IdConflict'::text, NULL::uuid, NULL::text;
        END IF;
        RETURN;
    END IF;

    SELECT i.number AS inumber, i.status AS istatus, i.last_payment_failed_at AS ifailed INTO v_invoice
      FROM billing.invoices i
     WHERE i.id = p_invoice AND i.account_id = p_account AND i.issued_at IS NOT NULL AND i.provider_invoice_id IS NOT NULL;
    IF NOT FOUND THEN
        RETURN QUERY SELECT 'InvoiceNotFound'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;
    IF p_kind = 'InvoicePayment' AND v_invoice.istatus NOT IN ('Open', 'Uncollectible') THEN
        RETURN QUERY SELECT 'InvoiceNotPayable'::text, NULL::uuid, NULL::text;
        RETURN;
    END IF;

    -- A second click gets the attempt that has no known result yet. The rule is BillingOperation.AwaitsSettlement, with the same
    -- one hour. A link is handed to the person who asked for it, so only their own pending link request answers again.
    SELECT o.id AS oid, o.status AS ostatus INTO v_existing
      FROM billing.billing_operations o
     WHERE o.account_id = p_account AND o.invoice_id = p_invoice AND o.kind = p_kind
       AND CASE WHEN p_kind = 'InvoiceDocument' THEN o.status = 'Pending' AND o.requested_by = p_user
                ELSE o.status = 'Pending'
                     OR ((o.status = 'Unknown' OR (o.status = 'Succeeded' AND o.result_url IS NULL))
                         AND o.requested_at > p_at - interval '1 hour'
                         AND (v_invoice.ifailed IS NULL OR v_invoice.ifailed < o.requested_at))
           END
     ORDER BY o.requested_at DESC, o.id
     LIMIT 1;
    IF FOUND THEN
        RETURN QUERY SELECT 'Existing'::text, v_existing.oid, v_existing.ostatus::text;
        RETURN;
    END IF;

    INSERT INTO billing.billing_operations (
        id, account_id, origin_workspace_id, requested_by, kind, invoice_id, status, attempts, requested_at)
    VALUES (p_operation, p_account, p_workspace, p_user, p_kind, p_invoice, 'Pending', 0, p_at);

    INSERT INTO account.account_admin_changes (id, account_id, kind, actor_user_id, summary, occurred_at)
    VALUES (
        gen_random_uuid(), p_account,
        CASE WHEN p_kind = 'InvoicePayment' THEN 'BillingInvoicePaymentRequested' ELSE 'BillingInvoiceDocumentRequested' END,
        p_user,
        CASE WHEN p_kind = 'InvoicePayment' THEN 'A payment of invoice ' ELSE 'A download of invoice ' END
            || v_invoice.inumber || ' was requested.',
        p_at);

    RETURN QUERY SELECT 'Accepted'::text, p_operation, 'Pending'::text;
END;
$$;

REVOKE ALL ON FUNCTION ops.request_billing_invoice_operation(uuid, uuid, uuid, uuid, text, uuid, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.request_billing_invoice_operation(uuid, uuid, uuid, uuid, text, uuid, timestamptz) TO notrelix_app;
