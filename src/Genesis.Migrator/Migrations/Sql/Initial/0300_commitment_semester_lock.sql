-- Every write to genesis.commitment must hold the semester's publish lock (ADR-0014).
-- The lock is the transaction-level advisory lock taken by the API with
--     SELECT pg_advisory_xact_lock(hashtext('publish:' || <semester id>))
-- The key text is "publish:" followed by the semester id; the C# string "publish:" + semesterId.ToString()
-- is byte-identical to PostgreSQL uuid::text (lowercase, hyphenated), so both sides hash the same value.
-- pg_advisory_xact_lock(bigint) is recorded in pg_locks with classid = high 32 bits, objid = low 32 bits
-- of the bigint key and objsubid = 1; hashtext returns int4, widened to bigint (sign-extended) for the key.
--
-- Statement-level AFTER triggers with transition tables see every row the statement touched, so one
-- check covers a multi-row INSERT ... SELECT. PostgreSQL forbids multi-event triggers and column lists
-- together with transition tables, hence three triggers on one function.
-- The error code GN001 is a custom SQLSTATE, deliberately not 55P03 (lock_not_available, which callers retry).

CREATE FUNCTION genesis.tg_commitment_semester_lock() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_missing uuid;
BEGIN
    SELECT x.semester_id INTO v_missing
      FROM (SELECT DISTINCT a.semester_id FROM affected a) x
     WHERE NOT EXISTS (
            SELECT 1 FROM pg_locks l
             WHERE l.locktype = 'advisory'
               AND l.pid = pg_backend_pid()
               AND l.granted
               AND l.objsubid = 1
               AND l.classid = ((hashtext('publish:' || x.semester_id::text)::bigint >> 32) & 4294967295)::oid
               AND l.objid   = (hashtext('publish:' || x.semester_id::text)::bigint & 4294967295)::oid)
     LIMIT 1;
    IF v_missing IS NOT NULL THEN
        RAISE EXCEPTION 'commitment write without the semester lock (semester %)', v_missing
            USING ERRCODE = 'GN001', CONSTRAINT = 'commitment_semester_lock';
    END IF;
    RETURN NULL;
END $$;

CREATE TRIGGER commitment_lock_ins AFTER INSERT ON genesis.commitment
    REFERENCING NEW TABLE AS affected
    FOR EACH STATEMENT EXECUTE FUNCTION genesis.tg_commitment_semester_lock();
CREATE TRIGGER commitment_lock_upd AFTER UPDATE ON genesis.commitment
    REFERENCING NEW TABLE AS affected
    FOR EACH STATEMENT EXECUTE FUNCTION genesis.tg_commitment_semester_lock();
CREATE TRIGGER commitment_lock_del AFTER DELETE ON genesis.commitment
    REFERENCING OLD TABLE AS affected
    FOR EACH STATEMENT EXECUTE FUNCTION genesis.tg_commitment_semester_lock();

-- A row cannot move to another semester: the lock check would only cover the new one.
CREATE FUNCTION genesis.tg_commitment_semester_immutable() RETURNS trigger
    LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'commitment.semester_id cannot change (from % to %)', OLD.semester_id, NEW.semester_id
        USING ERRCODE = 'GN001', CONSTRAINT = 'commitment_semester_immutable';
END $$;

CREATE TRIGGER commitment_semester_immutable BEFORE UPDATE OF semester_id ON genesis.commitment
    FOR EACH ROW WHEN (OLD.semester_id IS DISTINCT FROM NEW.semester_id)
    EXECUTE FUNCTION genesis.tg_commitment_semester_immutable();

-- TRUNCATE fires no row or transition-table trigger, so it is refused outright.
CREATE FUNCTION genesis.tg_commitment_no_truncate() RETURNS trigger
    LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'commitment cannot be truncated'
        USING ERRCODE = 'GN001', CONSTRAINT = 'commitment_semester_lock';
END $$;

CREATE TRIGGER commitment_no_truncate BEFORE TRUNCATE ON genesis.commitment
    FOR EACH STATEMENT EXECUTE FUNCTION genesis.tg_commitment_no_truncate();
