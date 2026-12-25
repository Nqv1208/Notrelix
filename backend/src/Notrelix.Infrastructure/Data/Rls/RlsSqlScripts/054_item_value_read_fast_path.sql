-- =============================================================================
-- 054_item_value_read_fast_path.sql — Item values and field options: one grant lookup per statement instead of one per row
-- =============================================================================
-- Why: see 030 and 031. work.board_item_values and work.field_options have no workspace column, so their read policy (008)
-- goes through the parent row and 031, which only rewrites the plain rule, left them alone. The policy then calls
-- ops.has_workspace_access() once per value: the status breakdown of a work report over 10,000 items spent 2.6 s in that
-- call and 0.05 s in everything else, against a budget of 3 s for the whole report (UC-ANA-T01).
--
-- What: the read policy keeps the same parent lookup and the same rule, with the first arm of 031 put before it:
--     (account_id, workspace_id) IN (SELECT ... FROM ops.accessible_workspace_pairs())   -- hashed, once per statement
--     OR ops.has_workspace_access(account_id, workspace_id)                              -- the original rule, unchanged
-- on the parent row. ops.accessible_workspace_pairs() lists only pairs the function accepts (030), so the first arm can only
-- short-circuit a row the function already accepts and no row becomes visible that was not before. The parent tables keep
-- their own policies, which also apply inside this one.
--
-- Only p_app_select changes: the write policies touch a few rows per statement and stay exactly as 008 made them. The apply
-- reruns 008 first on every start, so the plain rule is restored and rewritten each time.
-- =============================================================================

DO $$
BEGIN
    IF ops.table_exists('work', 'board_item_values') THEN
        ALTER POLICY p_app_select ON work.board_item_values USING (
            EXISTS (
                SELECT 1
                  FROM work.board_items i
                  JOIN work.board_fields f ON f.board_id = i.board_id
                 WHERE i.id = board_item_values.item_id
                   AND f.id = board_item_values.field_id
                   AND ((i.account_id, i.workspace_id) IN (SELECT p.account_id, p.workspace_id FROM ops.accessible_workspace_pairs() p)
                        OR ops.has_workspace_access(i.account_id, i.workspace_id))));
    END IF;

    IF ops.table_exists('work', 'field_options') THEN
        ALTER POLICY p_app_select ON work.field_options USING (
            EXISTS (
                SELECT 1
                  FROM work.board_fields f
                 WHERE f.id = field_options.field_id
                   AND ((f.account_id, f.workspace_id) IN (SELECT p.account_id, p.workspace_id FROM ops.accessible_workspace_pairs() p)
                        OR ops.has_workspace_access(f.account_id, f.workspace_id))));
    END IF;
END
$$;
