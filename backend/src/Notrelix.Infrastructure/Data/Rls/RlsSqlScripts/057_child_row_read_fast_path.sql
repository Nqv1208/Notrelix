-- =============================================================================
-- 057_child_row_read_fast_path.sql — Five more tables without a workspace column: each row asks its own parent
-- =============================================================================
-- Why: see 054. The read policy of these tables (008) tests whether a parent the caller may read exists. PostgreSQL answers it
-- by reading the whole parent table once and calls ops.has_workspace_access() for every row of it, whatever the query asks for:
-- the members of one board cost a call for every board of every customer.
--
-- What: the form of 054 with the parent of each table. The parent, the rule and the parent's own policy stay the same.
--
-- Only p_app_select changes: the write policies touch a few rows per statement and stay exactly as 008 made them. Every
-- --rls-apply runs all scripts again in order, so 008 restores the plain rule and this script rewrites it, whatever was there.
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
                    COALESCE((
                        SELECT (parent.account_id, parent.workspace_id) IN (SELECT p.account_id, p.workspace_id FROM ops.accessible_workspace_pairs() p)
                               OR ops.has_workspace_access(parent.account_id, parent.workspace_id)
                          FROM work.%3$I parent
                         WHERE parent.id = %1$I.%2$I), false))',
                child.name, child.parent_key, child.parent);
        END IF;
    END LOOP;
END
$$;
