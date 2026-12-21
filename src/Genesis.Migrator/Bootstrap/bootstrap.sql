-- Idempotent role, schema and extension bootstrap. Run by an administrative role without SUPERUSER
-- (CREATEROLE, CREATEDB, CREATE on the database). Source: P08 Fragment P08.1.

CREATE SCHEMA IF NOT EXISTS extensions;
CREATE EXTENSION IF NOT EXISTS btree_gist WITH SCHEMA extensions;
CREATE EXTENSION IF NOT EXISTS pg_trgm WITH SCHEMA extensions;

DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'genesis_migrator') THEN
    CREATE ROLE genesis_migrator LOGIN NOSUPERUSER NOBYPASSRLS;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'genesis_api') THEN
    CREATE ROLE genesis_api LOGIN NOSUPERUSER NOBYPASSRLS NOINHERIT;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'genesis_worker') THEN
    CREATE ROLE genesis_worker LOGIN NOSUPERUSER NOBYPASSRLS NOINHERIT;
  END IF;
END
$$;

-- Needed from PostgreSQL 16 on so the admin can create schemas owned by the migrator; repeat-safe.
GRANT genesis_migrator TO CURRENT_USER;

CREATE SCHEMA IF NOT EXISTS genesis AUTHORIZATION genesis_migrator;
CREATE SCHEMA IF NOT EXISTS genesis_meta AUTHORIZATION genesis_migrator;
CREATE SCHEMA IF NOT EXISTS hangfire AUTHORIZATION genesis_migrator;

REVOKE ALL ON SCHEMA genesis, genesis_meta, hangfire FROM PUBLIC;
GRANT USAGE ON SCHEMA genesis, hangfire TO genesis_api, genesis_worker;
GRANT USAGE ON SCHEMA extensions TO genesis_migrator, genesis_api, genesis_worker;

ALTER ROLE genesis_migrator SET search_path = genesis, extensions, public;
ALTER ROLE genesis_api SET search_path = genesis, extensions, public;
ALTER ROLE genesis_worker SET search_path = genesis, extensions, public;
ALTER ROLE genesis_migrator SET timezone = 'UTC';
ALTER ROLE genesis_api SET timezone = 'UTC';
ALTER ROLE genesis_worker SET timezone = 'UTC';
-- A transaction left open by a bug (an undisposed unit of work, a hung await) would keep the semester lock and a pooled
-- connection forever; the server ends such a session after a minute of idleness inside a transaction.
-- Set here because changing another role's settings needs CREATEROLE, which genesis_migrator does not hold.
ALTER ROLE genesis_api SET idle_in_transaction_session_timeout = '60s';
ALTER ROLE genesis_worker SET idle_in_transaction_session_timeout = '60s';

ALTER DEFAULT PRIVILEGES FOR ROLE genesis_migrator IN SCHEMA hangfire
  GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO genesis_api, genesis_worker;
ALTER DEFAULT PRIVILEGES FOR ROLE genesis_migrator IN SCHEMA hangfire
  GRANT USAGE, SELECT ON SEQUENCES TO genesis_api, genesis_worker;
-- Not limited to one schema: a schema-scoped REVOKE only subtracts from schema-scoped grants and leaves PUBLIC's
-- built-in EXECUTE on new functions in place.
ALTER DEFAULT PRIVILEGES FOR ROLE genesis_migrator REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;

-- Supabase API roles never get access to the application schemas (kept explicit; only when the roles exist).
DO $$
DECLARE
  r text;
BEGIN
  FOREACH r IN ARRAY ARRAY['anon', 'authenticated', 'service_role'] LOOP
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = r) THEN
      EXECUTE format('REVOKE ALL ON SCHEMA genesis, genesis_meta, hangfire FROM %I', r);
    END IF;
  END LOOP;
END
$$;
