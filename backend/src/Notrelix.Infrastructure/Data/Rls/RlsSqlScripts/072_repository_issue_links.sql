-- =============================================================================
-- 072_repository_issue_links.sql — GitHub issues mirrored as board items
-- =============================================================================
-- Skipped with a notice where the table does not exist yet.
SELECT ops.apply_scoped_business_policies('integration', 'repository_issue_links', true);

-- 020 takes the support login off every tenant table; the helper above brings it back, so it goes again here.
DO $$
BEGIN
    IF ops.table_exists('integration', 'repository_issue_links') THEN
        DROP POLICY IF EXISTS p_support_select ON integration.repository_issue_links;
    END IF;
END $$;
