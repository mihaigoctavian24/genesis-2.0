-- Placements change only in a draft. On UPDATE the guard checked only the NEW version, so moving a row from a
-- published version into a draft of the same faculty passed and silently changed the published timetable. A
-- placement now stays in its version: moving one is a delete in the source draft plus an insert in the target.
-- The function is replaced with the same name and SECURITY DEFINER settings; the rest of its body is unchanged.

CREATE OR REPLACE FUNCTION genesis.tg_placement_guard() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_status    text;
    v_period    bigint;
    v_version   uuid := CASE WHEN TG_OP = 'DELETE' THEN OLD.version_id ELSE NEW.version_id END;
BEGIN
    IF TG_OP = 'UPDATE' AND NEW.version_id IS DISTINCT FROM OLD.version_id THEN
        RAISE EXCEPTION 'placement: version_id cannot change (from % to %)', OLD.version_id, NEW.version_id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'placement_version_editable';
    END IF;
    SELECT status INTO v_status FROM genesis.timetable_version WHERE id = v_version;
    IF TG_OP = 'DELETE' THEN
        -- a missing version is the cascade delete of a draft or discarded version (version_delete policy)
        IF FOUND AND v_status NOT IN ('draft','discarded') THEN
            RAISE EXCEPTION 'placement: version % is %, not editable', v_version, v_status
                USING ERRCODE = 'check_violation', CONSTRAINT = 'placement_version_editable';
        END IF;
        RETURN OLD;
    END IF;
    IF NOT FOUND OR v_status IS DISTINCT FROM 'draft' THEN
        RAISE EXCEPTION 'placement: version % is %, not editable', v_version, coalesce(v_status, 'missing')
            USING ERRCODE = 'check_violation', CONSTRAINT = 'placement_version_editable';
    END IF;
    SELECT dp.week_mask INTO v_period
      FROM genesis.meeting_series ms
      JOIN genesis.component_section cs ON cs.id = ms.section_id
      JOIN genesis.offering_component oc ON oc.id = cs.component_id
      JOIN genesis.course_offering co ON co.id = oc.offering_id
      JOIN genesis.delivery_period dp ON dp.id = co.delivery_period_id
     WHERE ms.id = NEW.meeting_series_id;
    IF v_period IS NULL OR (NEW.week_mask & ~v_period) <> 0 THEN
        RAISE EXCEPTION 'placement: week mask % outside delivery period %', NEW.week_mask, v_period
            USING ERRCODE = 'check_violation', CONSTRAINT = 'placement_mask_in_period';
    END IF;
    NEW.updated_at := now();
    RETURN NEW;
END $$;
