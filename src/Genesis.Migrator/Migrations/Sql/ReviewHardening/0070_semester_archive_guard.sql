-- The archived-semester guard (invariant I17) and the audit-log guard, hardened.
--
-- 1. The retention exemption is no longer granted by the transaction context alone. Any session can set
--    genesis.context = 'retention' with set_config, and genesis_api holds UPDATE and DELETE on the seven tables the
--    archive guard covers, so the context by itself let the API rewrite archived data. The exemption now also
--    requires the effective role to be genesis_migrator, which the runtime roles neither are nor hold (they are
--    NOINHERIT and not members of it): the retention job runs through SECURITY DEFINER functions owned by the
--    migrator, inside which current_user is genesis_migrator. ctx_retention_exempt() is SECURITY INVOKER on purpose,
--    so current_user is the role executing the statement that fired the trigger.
--
-- 2. tg_semester_writable becomes SECURITY INVOKER for the same reason: inside a SECURITY DEFINER function
--    current_user would always be the owner. The semester lookup moves to the SECURITY DEFINER helper
--    semester_assert_writable, so it still runs under the owner's rights and still fails closed.
--
-- 3. On UPDATE the guard checks both row versions. Only commitment.semester_id was immutable, so on the other six
--    tables an UPDATE could move a row out of an archived semester into an open one.
--
-- The audit-log trigger uses the same exemption, so both guards follow one rule (P08 §9.6.1, §10.3).

CREATE FUNCTION genesis.ctx_retention_exempt() RETURNS boolean
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp
    AS $$ SELECT genesis.ctx_kind() = 'retention' AND current_user = 'genesis_migrator' $$;

GRANT EXECUTE ON FUNCTION genesis.ctx_retention_exempt() TO genesis_api, genesis_worker;

-- The semester lookup stays under the owner's rights (as before, it fails closed when the row cannot be seen); only
-- the exemption is evaluated under the caller's role, by the trigger, and passed in. The helper only raises or
-- returns, so a caller passing p_exempt = true directly gains nothing.
CREATE FUNCTION genesis.semester_assert_writable(p_semesters uuid[], p_exempt boolean) RETURNS void
    LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_semester uuid;
    v_status   text;
BEGIN
    FOREACH v_semester IN ARRAY p_semesters LOOP
        SELECT s.status INTO v_status FROM genesis.semester s WHERE s.id = v_semester;
        -- fail closed: a semester that cannot be found is not treated as open
        IF NOT FOUND THEN
            RAISE EXCEPTION 'semester % not found', v_semester
                USING ERRCODE = 'check_violation', CONSTRAINT = 'semester_archived';
        END IF;
        IF v_status = 'archived' AND NOT p_exempt THEN
            RAISE EXCEPTION 'semester % is archived', v_semester
                USING ERRCODE = 'check_violation', CONSTRAINT = 'semester_archived';
        END IF;
    END LOOP;
END $$;

GRANT EXECUTE ON FUNCTION genesis.semester_assert_writable(uuid[], boolean) TO genesis_api, genesis_worker;

CREATE OR REPLACE FUNCTION genesis.tg_semester_writable() RETURNS trigger
    LANGUAGE plpgsql SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
BEGIN
    PERFORM genesis.semester_assert_writable(
        CASE TG_OP
            WHEN 'INSERT' THEN ARRAY[(to_jsonb(NEW) ->> 'semester_id')::uuid]
            WHEN 'DELETE' THEN ARRAY[(to_jsonb(OLD) ->> 'semester_id')::uuid]
            ELSE ARRAY[(to_jsonb(OLD) ->> 'semester_id')::uuid, (to_jsonb(NEW) ->> 'semester_id')::uuid]
        END,
        genesis.ctx_retention_exempt());
    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
END $$;

CREATE OR REPLACE FUNCTION genesis.tg_audit_event_append_only() RETURNS trigger
    LANGUAGE plpgsql AS $$
BEGIN
    IF genesis.ctx_retention_exempt() THEN
        RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
    END IF;
    RAISE EXCEPTION 'audit_event is append-only'
        USING ERRCODE = 'GN002', CONSTRAINT = 'audit_event_append_only';
END $$;
