-- =============================================================================
-- 054_item_value_read_fast_path.sql — Item values and field options: each row asks its own parent, and mostly without a call
-- =============================================================================
-- Why: see 030 and 031. work.board_item_values and work.field_options have no workspace column, so their read policy (008)
-- goes through the parent row and 031, which only rewrites the plain rule, left them alone. Two costs have to be avoided:
--   1. ops.has_workspace_access() once per value: the status breakdown of a work report over 10,000 items spent 2.6 s in that
--      call and 0.05 s in everything else, against a budget of 3 s for the whole report (UC-ANA-T01).
--   2. a list of every parent. PostgreSQL may answer EXISTS (SELECT ... FROM parent) by reading the whole parent table once.
--      That table holds the rows of every customer, and each row of a Workspace the caller is not in costs the call of 1.
--
-- What: the read policy keeps the same parent and the same rule, in a form with neither cost:
--     (SELECT <rule> FROM parent WHERE parent.id = row.parent_id)
-- is a value, not a test for existence, so PostgreSQL can only answer it for one row at a time, by the parent's key. The rule is
--     (account_id, workspace_id) IN (SELECT ... FROM ops.accessible_workspace_pairs())   -- hashed, once per statement
--     OR ops.has_workspace_access(account_id, workspace_id)                              -- the original rule, unchanged
-- ops.accessible_workspace_pairs() lists only pairs the function accepts (030), so the first arm can only short-circuit a row
-- the function already accepts and no row becomes visible that was not before. A row without a parent, or whose parent the
-- caller cannot read, reads as no (COALESCE). The parent tables keep their own policies, which also apply inside this one.
--
-- Only p_app_select changes: the write policies touch a few rows per statement and stay exactly as 008 made them. Every
-- --rls-apply runs all scripts again in order, so 008 restores the plain rule and this script rewrites it, whatever was there.
-- =============================================================================

DO $$
BEGIN
    IF ops.table_exists('work', 'board_item_values') THEN
        -- The value's field must belong to the item's board. That is compared in the answer and not in the search, so that the item
        -- is always found by its own key and never by way of the board's other items.
        ALTER POLICY p_app_select ON work.board_item_values USING (
            COALESCE((
                SELECT i.board_id = (SELECT f.board_id FROM work.board_fields f WHERE f.id = board_item_values.field_id)
                       AND ((i.account_id, i.workspace_id) IN (SELECT p.account_id, p.workspace_id FROM ops.accessible_workspace_pairs() p)
                            OR ops.has_workspace_access(i.account_id, i.workspace_id))
                  FROM work.board_items i
                 WHERE i.id = board_item_values.item_id), false));
    END IF;

    IF ops.table_exists('work', 'field_options') THEN
        ALTER POLICY p_app_select ON work.field_options USING (
            COALESCE((
                SELECT (f.account_id, f.workspace_id) IN (SELECT p.account_id, p.workspace_id FROM ops.accessible_workspace_pairs() p)
                       OR ops.has_workspace_access(f.account_id, f.workspace_id)
                  FROM work.board_fields f
                 WHERE f.id = field_options.field_id), false));
    END IF;
END
$$;
