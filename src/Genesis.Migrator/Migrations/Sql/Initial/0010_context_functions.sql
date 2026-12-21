-- Transaction-context getters read by the row-level-security policies, and the updated_at trigger function.
-- Every getter tolerates a missing setting (current_setting(name, true)): a session without context sees NULL or an empty list.

CREATE FUNCTION genesis.ctx_user_id() RETURNS uuid
    LANGUAGE sql STABLE PARALLEL SAFE
    AS $$ SELECT NULLIF(current_setting('genesis.user_id', true), '')::uuid $$;

CREATE FUNCTION genesis.ctx_faculty_ids() RETURNS uuid[]
    LANGUAGE sql STABLE PARALLEL SAFE
    AS $$ SELECT COALESCE(NULLIF(current_setting('genesis.faculty_ids', true), ''), '{}')::uuid[] $$;

CREATE FUNCTION genesis.ctx_roles() RETURNS text[]
    LANGUAGE sql STABLE PARALLEL SAFE
    AS $$ SELECT COALESCE(NULLIF(current_setting('genesis.roles', true), ''), '{}')::text[] $$;

CREATE FUNCTION genesis.ctx_kind() RETURNS text
    LANGUAGE sql STABLE PARALLEL SAFE
    AS $$ SELECT COALESCE(NULLIF(current_setting('genesis.context', true), ''), 'user') $$;

CREATE FUNCTION genesis.ctx_proposal_id() RETURNS uuid
    LANGUAGE sql STABLE PARALLEL SAFE
    AS $$ SELECT NULLIF(current_setting('genesis.proposal_id', true), '')::uuid $$;

CREATE FUNCTION genesis.ctx_override_id() RETURNS uuid
    LANGUAGE sql STABLE PARALLEL SAFE
    AS $$ SELECT NULLIF(current_setting('genesis.override_id', true), '')::uuid $$;

CREATE FUNCTION genesis.ctx_run_id() RETURNS uuid
    LANGUAGE sql STABLE PARALLEL SAFE
    AS $$ SELECT NULLIF(current_setting('genesis.run_id', true), '')::uuid $$;

CREATE FUNCTION genesis.tg_set_updated_at() RETURNS trigger
    LANGUAGE plpgsql AS $$
BEGIN
    NEW.updated_at := now();
    RETURN NEW;
END $$;
