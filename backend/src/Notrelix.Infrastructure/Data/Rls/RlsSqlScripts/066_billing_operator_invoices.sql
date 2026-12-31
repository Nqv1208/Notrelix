-- =============================================================================
-- 066_billing_operator_invoices.sql — The platform operator reads invoices and records a void or a credit on them
-- =============================================================================
-- The operator login may read every invoice and change only the state columns a void or a credit moves. What was issued
-- (number, amounts, buyer, lines) it cannot write, and it can neither insert nor delete an invoice.
-- A database that is still being upgraded has no credited_amount column yet; until it does the operator may do nothing here.
-- =============================================================================

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.columns
                WHERE table_schema = 'billing' AND table_name = 'invoices' AND column_name = 'credited_amount') THEN
        EXECUTE 'GRANT SELECT, UPDATE (status, credited_amount, version, updated_at, updated_by) ON billing.invoices TO notrelix_operator';
        PERFORM ops.create_policy('billing', 'invoices', 'p_operator_select', 'SELECT', 'notrelix_operator', 'true', NULL);
        PERFORM ops.create_policy('billing', 'invoices', 'p_operator_update', 'UPDATE', 'notrelix_operator', 'true', 'true');
    END IF;
END $$;
