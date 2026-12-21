-- An archived semester is read-only for the tables that carry semester_id and are written during the semester,
-- except in the retention context. Fail closed: a semester that cannot be found is not treated as open.

CREATE FUNCTION genesis.tg_semester_writable() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_semester uuid := (to_jsonb(CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END) ->> 'semester_id')::uuid;
    v_status   text;
BEGIN
    SELECT s.status INTO v_status FROM genesis.semester s WHERE s.id = v_semester;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'semester % not found', v_semester
            USING ERRCODE = 'check_violation', CONSTRAINT = 'semester_archived';
    END IF;
    IF v_status = 'archived' AND genesis.ctx_kind() <> 'retention' THEN
        RAISE EXCEPTION 'semester % is archived', v_semester
            USING ERRCODE = 'check_violation', CONSTRAINT = 'semester_archived';
    END IF;
    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
END $$;

DO $$
DECLARE
    t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['commitment', 'booking', 'session_occurrence', 'scheduling_rule',
                             'constraint_override', 'conflict_thread', 'teacher_availability'] LOOP
        EXECUTE format('CREATE TRIGGER %I BEFORE INSERT OR UPDATE OR DELETE ON genesis.%I
                        FOR EACH ROW EXECUTE FUNCTION genesis.tg_semester_writable()', t || '_semester_writable', t);
    END LOOP;
END $$;
