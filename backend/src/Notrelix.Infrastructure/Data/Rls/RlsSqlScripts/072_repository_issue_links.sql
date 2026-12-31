-- =============================================================================
-- 072_repository_issue_links.sql — GitHub issues mirrored as board items
-- =============================================================================
-- Skipped with a notice where the table does not exist yet.
SELECT ops.apply_scoped_business_policies('integration', 'repository_issue_links', true);
