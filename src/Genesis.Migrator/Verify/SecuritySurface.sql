-- Plain-text listing of the security surface: roles, schema owners and ACLs, per-relation owner / RLS / grants,
-- policies, functions and triggers. One sorted line per fact, no definition text and no NOT NULL constraint rows,
-- so the listing is the same on every supported PostgreSQL major. Sorted with the C collation.
SELECT line FROM (
  SELECT 'role|' || rolname || '|super=' || rolsuper || '|bypassrls=' || rolbypassrls || '|createdb=' || rolcreatedb
         || '|createrole=' || rolcreaterole || '|inherit=' || rolinherit || '|login=' || rolcanlogin
         || '|replication=' || rolreplication AS line
  FROM pg_roles
  WHERE rolname IN ('genesis_migrator', 'genesis_api', 'genesis_worker')

  UNION ALL
  SELECT 'schema|' || n.nspname || '|owner=' || pg_get_userbyid(n.nspowner)
  FROM pg_namespace n WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')

  UNION ALL
  SELECT 'schema-acl|' || n.nspname || '|' || CASE a.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END
         || '|' || a.privilege_type
  FROM pg_namespace n
  CROSS JOIN LATERAL aclexplode(COALESCE(n.nspacl, acldefault('n'::"char", n.nspowner))) a
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')

  UNION ALL
  SELECT 'relation|' || n.nspname || '.' || c.relname || '|kind=' || c.relkind::text || '|owner=' || pg_get_userbyid(c.relowner)
         || '|rls=' || c.relrowsecurity || '|force=' || c.relforcerowsecurity
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire') AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')

  UNION ALL
  SELECT 'relation-acl|' || n.nspname || '.' || c.relname || '|'
         || CASE a.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END || '|' || a.privilege_type
  FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
  CROSS JOIN LATERAL aclexplode(COALESCE(c.relacl, acldefault((CASE WHEN c.relkind = 'S' THEN 's' ELSE 'r' END)::"char", c.relowner))) a
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire') AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')
    AND a.privilege_type <> 'MAINTAIN'

  UNION ALL
  SELECT 'column-acl|' || n.nspname || '.' || c.relname || '.' || t.attname || '|'
         || CASE a.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END || '|' || a.privilege_type
  FROM pg_attribute t
  JOIN pg_class c ON c.oid = t.attrelid
  JOIN pg_namespace n ON n.oid = c.relnamespace
  CROSS JOIN LATERAL aclexplode(t.attacl) a
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire') AND t.attacl IS NOT NULL AND NOT t.attisdropped

  UNION ALL
  SELECT 'policy|' || schemaname || '.' || tablename || '|' || policyname || '|cmd=' || cmd || '|permissive=' || permissive
         || '|roles=' || (SELECT string_agg(r, ',' ORDER BY r COLLATE "C") FROM unnest(roles) r)
  FROM pg_policies
  WHERE schemaname IN ('genesis', 'genesis_meta', 'hangfire')

  UNION ALL
  SELECT 'function|' || n.nspname || '.' || p.proname || '(' || pg_get_function_identity_arguments(p.oid) || ')|owner='
         || pg_get_userbyid(p.proowner) || '|secdef=' || p.prosecdef || '|config=' || COALESCE(array_to_string(p.proconfig, ';'), '')
  FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')

  UNION ALL
  SELECT 'function-acl|' || n.nspname || '.' || p.proname || '(' || pg_get_function_identity_arguments(p.oid) || ')|'
         || CASE a.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END || '|' || a.privilege_type
  FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
  CROSS JOIN LATERAL aclexplode(COALESCE(p.proacl, acldefault('f'::"char", p.proowner))) a
  WHERE n.nspname IN ('genesis', 'genesis_meta', 'hangfire')

  UNION ALL
  SELECT 'trigger|' || n.nspname || '.' || c.relname || '|' || g.tgname || '|enabled=' || g.tgenabled::text
         || '|deferrable=' || g.tgdeferrable || '|initially_deferred=' || g.tginitdeferred
  FROM pg_trigger g
  JOIN pg_class c ON c.oid = g.tgrelid
  JOIN pg_namespace n ON n.oid = c.relnamespace
  WHERE NOT g.tgisinternal AND n.nspname IN ('genesis', 'genesis_meta', 'hangfire')
) s
ORDER BY line COLLATE "C";
