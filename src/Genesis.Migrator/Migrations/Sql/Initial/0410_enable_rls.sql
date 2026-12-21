-- Row-level security is enabled on every table of the schema and never forced: the table owner
-- (genesis_migrator) and the SECURITY DEFINER guards must see neighbouring rows regardless of policies.
-- The Supabase API roles receive nothing.

DO $$
DECLARE
    t record;
    r text;
BEGIN
    FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'genesis' LOOP
        EXECUTE format('ALTER TABLE genesis.%I ENABLE ROW LEVEL SECURITY', t.tablename);
    END LOOP;
    FOREACH r IN ARRAY ARRAY['anon', 'authenticated', 'service_role'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = r) THEN
            EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA genesis FROM %I', r);
        END IF;
    END LOOP;
END $$;
