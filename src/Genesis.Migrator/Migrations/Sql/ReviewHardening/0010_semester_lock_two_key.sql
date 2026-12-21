-- The semester lock (ADR-0014) moves to the two-key advisory form, in the application's own key space:
--     SELECT pg_advisory_xact_lock(1195724371, hashtext('publish:' || <semester id>))
-- 1195724371 = 0x47454E53 ('GENS') is the namespace key; the second key is the 32-bit hash of the semester's key text.
-- pg_advisory_xact_lock(int4, int4) is recorded in pg_locks with classid = first key, objid = second key (both as
-- unsigned 32-bit oids) and objsubid = 2, so a single-key (bigint) lock, whose objsubid is 1, never matches.
--
-- The check also requires mode = 'ExclusiveLock': pg_advisory_xact_lock_shared takes the same key in ShareLock mode,
-- which any number of transactions can hold together, so a shared lock would not serialise the writers.

CREATE OR REPLACE FUNCTION genesis.tg_commitment_semester_lock() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_missing uuid;
BEGIN
    SELECT x.semester_id INTO v_missing
      FROM (SELECT DISTINCT a.semester_id FROM affected a) x
     WHERE NOT EXISTS (
            SELECT 1 FROM pg_catalog.pg_locks l
             WHERE l.locktype = 'advisory'
               AND l.pid = pg_catalog.pg_backend_pid()
               AND l.granted
               AND l.mode = 'ExclusiveLock'
               AND l.objsubid = 2
               AND l.classid = 1195724371::oid
               AND l.objid   = (pg_catalog.hashtext('publish:' || x.semester_id::text)::bigint & 4294967295)::oid)
     LIMIT 1;
    IF v_missing IS NOT NULL THEN
        RAISE EXCEPTION 'commitment write without the semester lock (semester %)', v_missing
            USING ERRCODE = 'GN001', CONSTRAINT = 'commitment_semester_lock';
    END IF;
    RETURN NULL;
END $$;
