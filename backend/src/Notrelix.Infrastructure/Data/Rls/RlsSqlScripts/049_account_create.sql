-- =============================================================================
-- 049_account_create.sql — A verified person creates an additional Account through one bounded function
-- =============================================================================
-- A new Account has no grant yet, so no tenant policy lets the application login insert it, its first member or its grant.
-- Nothing is widened: the three rows are written by one owner-defined function with one narrow job.
--
--   ops.create_account(name, slug, legal name, at)   the signed-in person, with a confirmed email, creates a Team Account
--                                                    and becomes its only Owner. Answers 'created', 'slug-taken',
--                                                    'limit' (10 owned Accounts) or 'denied'.
--
-- The person is always the request's signed-in user (never an argument), the request must be the application scope or the
-- user scope a global request runs in (never the worker or a token scope), and the
-- person's own row is locked first so two creates by the same person run one by one and the limit cannot be passed by a race.
-- The slug is settled by the unique index idx_account_slug (ON CONFLICT), so two creates of one slug leave exactly one row.
-- An Account the person owns counts while it exists, closed or not; a deleted one does not.
-- =============================================================================

CREATE OR REPLACE FUNCTION ops.create_account(
    p_name text, p_slug text, p_legal_name text, p_at timestamptz)
RETURNS TABLE (o_outcome text, o_account_id uuid)
LANGUAGE plpgsql
VOLATILE
SECURITY DEFINER
SET search_path = pg_catalog, account, authz, identity, ops, pg_temp
AS $$
DECLARE
    v_caller uuid := ops.current_user_id();
    v_id uuid := gen_random_uuid();
    v_inserted uuid;
BEGIN
    IF p_name IS NULL OR btrim(p_name) = '' OR char_length(p_name) > 160
       OR p_slug IS NULL OR p_slug !~ '^[a-z0-9]+(-[a-z0-9]+)*$' OR char_length(p_slug) NOT BETWEEN 3 AND 63
       OR (p_legal_name IS NOT NULL AND char_length(p_legal_name) > 200)
       OR p_at IS NULL
       OR ops.current_request_scope() NOT IN ('app', 'user')
       OR v_caller IS NULL THEN
        RETURN QUERY SELECT 'denied'::text, NULL::uuid;
        RETURN;
    END IF;

    -- Serializes this person's creates; also proves the person exists and has a confirmed email.
    PERFORM 1 FROM identity.users u
     WHERE u.id = v_caller AND u.deleted_at IS NULL AND u.email_confirmed
       FOR UPDATE;
    IF NOT FOUND THEN
        RETURN QUERY SELECT 'denied'::text, NULL::uuid;
        RETURN;
    END IF;

    IF (SELECT count(*) FROM account.account_members m
          JOIN account.accounts a ON a.id = m.account_id AND a.deleted_at IS NULL
         WHERE m.user_id = v_caller AND m.role = 'Owner' AND m.status = 'Active' AND m.deleted_at IS NULL) >= 10 THEN
        RETURN QUERY SELECT 'limit'::text, NULL::uuid;
        RETURN;
    END IF;

    INSERT INTO account.accounts (id, name, slug, legal_name, status, type, created_at, created_by)
    VALUES (v_id, btrim(p_name), p_slug, NULLIF(btrim(p_legal_name), ''), 'Active', 'Team', p_at, v_caller)
    ON CONFLICT (slug) DO NOTHING
    RETURNING id INTO v_inserted;
    IF v_inserted IS NULL THEN
        RETURN QUERY SELECT 'slug-taken'::text, NULL::uuid;
        RETURN;
    END IF;

    INSERT INTO account.account_members (id, account_id, user_id, role, status, created_at, created_by)
    VALUES (gen_random_uuid(), v_id, v_caller, 'Owner', 'Active', p_at, v_caller);

    INSERT INTO authz.access_grants AS g (
        id, account_id, workspace_id, user_id, source_context, membership_status, role_codes,
        permission_codes, is_account_admin, is_workspace_admin, granted_at, updated_at)
    VALUES (
        gen_random_uuid(), v_id, NULL, v_caller, 'Account', 'Active', ARRAY['Owner']::text[],
        ARRAY[]::text[], true, false, p_at, p_at);

    RETURN QUERY SELECT 'created'::text, v_id;
END;
$$;

REVOKE ALL ON FUNCTION ops.create_account(text, text, text, timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.create_account(text, text, text, timestamptz) TO notrelix_app;

-- -----------------------------------------------------------------------------
-- Idempotency of a request that names no Account. Creating the person's next Account is a global request, so its key lives in
-- the partition user:{N} (IdempotencyPartitionFactory): visible and writable to that person alone. Every other arm is kept as
-- 016 defined it.
-- -----------------------------------------------------------------------------
CREATE OR REPLACE FUNCTION ops.has_idempotency_scope(p_scope text)
RETURNS boolean
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = pg_catalog, ops, pg_temp
AS $$
    SELECT CASE
        WHEN p_scope ~ '^account:[0-9a-f]{32}:workspace:[0-9a-f]{32}$'
            THEN ops.has_workspace_access(substr(p_scope, 9, 32)::uuid, substr(p_scope, 52, 32)::uuid)
        WHEN p_scope ~ '^account:[0-9a-f]{32}:user:[0-9a-f]{32}$'
            THEN substr(p_scope, 47, 32)::uuid = ops.current_user_id()
                 AND ops.has_account_access(substr(p_scope, 9, 32)::uuid)
        WHEN p_scope ~ '^account:[0-9a-f]{32}$'
            THEN ops.has_account_access(substr(p_scope, 9, 32)::uuid)
        WHEN p_scope ~ '^user:[0-9a-f]{32}$'
            THEN substr(p_scope, 6, 32)::uuid = ops.current_user_id()
        ELSE false
    END;
$$;
REVOKE ALL ON FUNCTION ops.has_idempotency_scope(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ops.has_idempotency_scope(text) TO notrelix_app, notrelix_worker;
