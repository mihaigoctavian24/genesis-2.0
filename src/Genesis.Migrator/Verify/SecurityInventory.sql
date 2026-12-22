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

-- invariant: table_count_is_63
SELECT count(*) AS actual, 63 AS expected
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'genesis' AND c.relkind IN ('r', 'p')
HAVING count(*) <> 63;

-- invariant: policy_count_is_117
SELECT count(*) AS actual, 117 AS expected
FROM pg_policies
WHERE schemaname = 'genesis'
HAVING count(*) <> 117;

-- invariant: api_all_policy_count_is_45
SELECT count(*) AS actual, 45 AS expected
FROM pg_policies
WHERE schemaname = 'genesis' AND policyname = 'api_all'
HAVING count(*) <> 45;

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

-- invariant: public_has_no_execute_on_genesis_functions
SELECT function_name FROM (
  SELECT n.nspname || '.' || p.proname || '(' || pg_get_function_identity_arguments(p.oid) || ')' AS function_name
  FROM pg_proc p
  JOIN pg_namespace n ON n.oid = p.pronamespace
  CROSS JOIN LATERAL aclexplode(COALESCE(p.proacl, acldefault('f'::"char", p.proowner))) a
  WHERE n.nspname = 'genesis' AND a.grantee = 0 AND a.privilege_type = 'EXECUTE'
) f
ORDER BY function_name COLLATE "C";

-- invariant: security_definer_functions_pin_search_path
SELECT function_name, config FROM (
  SELECT n.nspname || '.' || p.proname || '(' || pg_get_function_identity_arguments(p.oid) || ')' AS function_name,
         COALESCE(array_to_string(p.proconfig, ';'), '') AS config
  FROM pg_proc p
  JOIN pg_namespace n ON n.oid = p.pronamespace
  WHERE n.nspname = 'genesis' AND p.prosecdef
    AND NOT COALESCE(p.proconfig @> ARRAY['search_path=genesis, pg_temp'], false)
) f
ORDER BY function_name COLLATE "C";

-- invariant: audit_event_not_writable_by_runtime_roles
SELECT role, priv FROM (
  SELECT r.rolname::text AS role, priv
  FROM pg_roles r
  CROSS JOIN unnest(ARRAY['UPDATE', 'DELETE', 'TRUNCATE']) AS priv
  WHERE r.rolname IN ('genesis_api', 'genesis_worker')
    AND has_table_privilege(r.oid, 'genesis.audit_event'::regclass, priv)
) g
ORDER BY role COLLATE "C", priv COLLATE "C";

-- invariant: worker_privileges_are_the_expected_set
SELECT what FROM (
  SELECT 'table ' || c.relname || ' ' || a.privilege_type AS what
  FROM pg_class c
  JOIN pg_namespace n ON n.oid = c.relnamespace
  CROSS JOIN LATERAL aclexplode(COALESCE(c.relacl, acldefault('r'::"char", c.relowner))) a
  WHERE n.nspname = 'genesis' AND a.grantee = 'genesis_worker'::regrole
  UNION ALL
  SELECT 'column ' || c.relname || '.' || t.attname || ' ' || a.privilege_type
  FROM pg_attribute t
  JOIN pg_class c ON c.oid = t.attrelid
  JOIN pg_namespace n ON n.oid = c.relnamespace
  CROSS JOIN LATERAL aclexplode(t.attacl) a
  WHERE n.nspname = 'genesis' AND t.attacl IS NOT NULL AND NOT t.attisdropped AND a.grantee = 'genesis_worker'::regrole
) w
WHERE what NOT IN (
  'table generation_run SELECT', 'table generation_snapshot SELECT', 'table timetable SELECT',
  'table timetable_version SELECT', 'table meeting_series SELECT',
  'table timetable_version INSERT', 'table placement INSERT', 'table audit_event INSERT',
  'column generation_run.status UPDATE', 'column generation_run.attempt UPDATE', 'column generation_run.progress UPDATE',
  'column generation_run.heartbeat_at UPDATE', 'column generation_run.started_at UPDATE',
  'column generation_run.finished_at UPDATE', 'column generation_run.result_version_id UPDATE',
  'column generation_run.error UPDATE', 'column generation_run.updated_at UPDATE')
ORDER BY what COLLATE "C";
