-- Security invariants of the database. Each block is one invariant: the query returns the violating rows, so an
-- empty result means the invariant holds. `genesis-migrator verify` runs every block as the connecting role.
-- A block starts with the marker line `-- invariant: <name>`.

-- invariant: row_level_security_enabled_and_not_forced
SELECT c.relname AS table_name, c.relrowsecurity AS rls, c.relforcerowsecurity AS forced
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'genesis'
  AND c.relkind IN ('r', 'p')
  AND (NOT c.relrowsecurity OR c.relforcerowsecurity)
ORDER BY c.relname COLLATE "C";

-- invariant: table_count_is_62
SELECT count(*) AS actual, 62 AS expected
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'genesis' AND c.relkind IN ('r', 'p')
HAVING count(*) <> 62;

-- invariant: policy_count_is_84
SELECT count(*) AS actual, 84 AS expected
FROM pg_policies
WHERE schemaname = 'genesis'
HAVING count(*) <> 84;

-- invariant: api_all_policy_count_is_55
SELECT count(*) AS actual, 55 AS expected
FROM pg_policies
WHERE schemaname = 'genesis' AND policyname = 'api_all'
HAVING count(*) <> 55;

-- invariant: application_objects_owned_by_migrator
SELECT kind, name, owner FROM (
  SELECT 'schema' AS kind, n.nspname::text AS name, pg_get_userbyid(n.nspowner)::text AS owner
  FROM pg_namespace n WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')
  UNION ALL
  SELECT 'relation:' || c.relkind::text, n.nspname || '.' || c.relname, pg_get_userbyid(c.relowner)::text
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')
  UNION ALL
  SELECT 'function', n.nspname || '.' || p.proname, pg_get_userbyid(p.proowner)::text
  FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')
  UNION ALL
  SELECT 'type', n.nspname || '.' || t.typname, pg_get_userbyid(t.typowner)::text
  FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')
    AND t.typtype IN ('e', 'd', 'r', 'm')
) o
WHERE owner <> 'genesis_migrator'
ORDER BY kind COLLATE "C", name COLLATE "C";

-- invariant: no_application_objects_in_public
SELECT kind, name FROM (
  SELECT 'relation:' || c.relkind::text AS kind, c.relname::text AS name, 'pg_class'::regclass AS cat, c.oid AS oid
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f', 'c')
  UNION ALL
  SELECT 'function', p.proname::text, 'pg_proc'::regclass, p.oid
  FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
  WHERE n.nspname = 'public'
  UNION ALL
  SELECT 'type', t.typname::text, 'pg_type'::regclass, t.oid
  FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
  WHERE n.nspname = 'public' AND t.typtype IN ('e', 'd', 'r', 'm')
) o
WHERE NOT EXISTS (
  SELECT 1 FROM pg_depend d WHERE d.classid = o.cat AND d.objid = o.oid AND d.deptype = 'e')
ORDER BY kind COLLATE "C", name COLLATE "C";

-- invariant: api_roles_have_no_rights_on_application_schemas
SELECT r.rolname::text AS role, x.what
FROM pg_roles r
CROSS JOIN LATERAL (
  SELECT 'schema ' || n.nspname || ' ' || priv AS what
  FROM pg_namespace n, unnest(ARRAY['USAGE', 'CREATE']) AS priv
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')
    AND has_schema_privilege(r.oid, n.oid, priv)
  UNION ALL
  SELECT 'table ' || n.nspname || '.' || c.relname
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')
    AND c.relkind IN ('r', 'p', 'v', 'm', 'f')
    AND has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER')
  UNION ALL
  SELECT 'function ' || n.nspname || '.' || p.proname
  FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')
    AND has_function_privilege(r.oid, p.oid, 'EXECUTE')
) x
WHERE r.rolname IN ('anon', 'authenticated', 'service_role')
ORDER BY r.rolname COLLATE "C", x.what COLLATE "C";

-- invariant: genesis_roles_are_not_superuser_or_bypassrls
SELECT rolname::text AS role, rolsuper AS superuser, rolbypassrls AS bypassrls
FROM pg_roles
WHERE rolname IN ('genesis_migrator', 'genesis_api', 'genesis_worker')
  AND (rolsuper OR rolbypassrls)
ORDER BY rolname COLLATE "C";
