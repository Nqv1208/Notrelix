-- Live co-editing storage (docs.page_collab_state, docs.page_collab_update). Both tables carry their account and
-- workspace, so the standard business scope applies: the application login reads and writes only rows of
-- workspaces it may access (the collab endpoints run as the person the collab server acts for), the worker sees
-- every row for the compaction sweep, and the support readonly role has no access.
SELECT ops.apply_scoped_business_policies('docs', 'page_collab_state', true);
SELECT ops.apply_scoped_business_policies('docs', 'page_collab_update', true);

-- The helper also creates the support SELECT policy that 020 removes from every tenant table; drop it again.
DROP POLICY IF EXISTS p_support_select ON docs.page_collab_state;
DROP POLICY IF EXISTS p_support_select ON docs.page_collab_update;
