-- =============================================================================
-- 057_child_row_read_fast_path.sql — Rows without a workspace column: one grant lookup per statement instead of one per parent
-- =============================================================================
-- Why: see 054. Five more tables have no workspace column, so their read policy (008) goes through the parent row and 031, which
-- only rewrites the plain rule, left them alone. PostgreSQL answers that policy by listing every parent the login may read and
-- calls ops.has_workspace_access() once for each of them, whatever the query asks for: the members of one board cost a call for
-- every board of the Workspace.
--
-- What: the read policy keeps the same parent lookup and the same rule, with the first arm of 031 put before it, exactly as in
-- 054. ops.accessible_workspace_pairs() lists only pairs the function accepts (030), so the first arm can only short-circuit a
-- parent the function already accepts and no row becomes visible that was not before. The parent tables keep their own policies,
-- which also apply inside this one.
--
-- Only p_app_select changes: the write policies touch a few rows per statement and stay exactly as 008 made them. The apply
-- reruns 008 first on every start, so the plain rule is restored and rewritten each time.
-- =============================================================================

DO $$
DECLARE
    child record;
BEGIN
    FOR child IN
        SELECT * FROM (VALUES
            ('board_members', 'board_id', 'boards'),
            ('checklist_items', 'checklist_id', 'checklists'),
            ('approval_steps', 'approval_request_id', 'approval_requests'),
            ('saved_filter_rules', 'saved_filter_id', 'saved_filters'),
            ('saved_filter_sort_rules', 'saved_filter_id', 'saved_filters')
        ) AS t(name, parent_key, parent)
    LOOP
        IF ops.table_exists('work', child.name) THEN
            EXECUTE format(
                'ALTER POLICY p_app_select ON work.%1$I USING (
                    EXISTS (
                        SELECT 1
                          FROM work.%3$I parent
                         WHERE parent.id = %1$I.%2$I
                           AND ((parent.account_id, parent.workspace_id) IN (SELECT p.account_id, p.workspace_id FROM ops.accessible_workspace_pairs() p)
                                OR ops.has_workspace_access(parent.account_id, parent.workspace_id))))',
                child.name, child.parent_key, child.parent);
        END IF;
    END LOOP;
END
$$;
