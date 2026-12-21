-- A commitment's semester and faculty follow from its source; the writer can no longer label them freely.
--
-- Semester (ADR-0014): the lock trigger proves only that the session holds the lock of the semester written in the
-- row. A commitment labelled with semester S1 that belongs to an occurrence, booking or proposal of S2 would need
-- only S1's lock and could run concurrently with S2's publish, so the label must be the source's semester:
--   occurrence -> session_occurrence.semester_id, booking -> booking.semester_id,
--   proposal -> conflict_thread.semester_id of the proposal's thread.
-- Refused with GN001 (commitment_semester_consistent), the code of the other semester-lock guards.
-- The interval is deliberately not checked against semester.start_date..end_date: exam bookings fall in the exam
-- session after the semester's last teaching day, so such a check would refuse legitimate rows. Occurrences are tied
-- to the semester's teaching weeks by their own foreign key.
--
-- Faculty (ADR-0006, second barrier): commitment_write lets a context write rows whose faculty_id is one of its
-- faculties, so the column must be the source's faculty, not the writer's choice:
--   occurrence -> exactly session_occurrence.faculty_id;
--   booking    -> NULL (a general-secretariat commitment) or booking.requesting_faculty_id;
--   proposal   -> NULL, or a faculty of the proposal (affected_faculty_ids) or the thread's owner faculty.
-- Refused with check_violation (commitment_faculty_consistent).
--
-- A row without exactly one source is left to commitment_source_ck, and a source that does not exist to the foreign
-- keys, so those keep their own error codes; both refuse the write. SECURITY DEFINER so the check sees the source
-- rows whatever the caller's policies; the search_path is pinned and every name is qualified.

CREATE FUNCTION genesis.tg_commitment_source_consistent() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_semester   uuid;
    v_faculty_ok boolean;
BEGIN
    IF num_nonnulls(NEW.occurrence_id, NEW.booking_id, NEW.proposal_id) <> 1 THEN
        RETURN NEW;
    END IF;
    IF NEW.occurrence_id IS NOT NULL THEN
        SELECT so.semester_id, NEW.faculty_id IS NOT DISTINCT FROM so.faculty_id
          INTO v_semester, v_faculty_ok
          FROM genesis.session_occurrence so
         WHERE so.id = NEW.occurrence_id;
    ELSIF NEW.booking_id IS NOT NULL THEN
        SELECT b.semester_id, NEW.faculty_id IS NULL OR NEW.faculty_id = b.requesting_faculty_id
          INTO v_semester, v_faculty_ok
          FROM genesis.booking b
         WHERE b.id = NEW.booking_id;
    ELSIF NEW.proposal_id IS NOT NULL THEN
        SELECT t.semester_id,
               NEW.faculty_id IS NULL OR NEW.faculty_id = ANY (p.affected_faculty_ids) OR NEW.faculty_id = t.owner_faculty_id
          INTO v_semester, v_faculty_ok
          FROM genesis.conflict_proposal p
          JOIN genesis.conflict_thread t ON t.id = p.thread_id
         WHERE p.id = NEW.proposal_id;
    END IF;

    IF NOT FOUND THEN
        RETURN NEW;
    END IF;
    IF v_semester IS DISTINCT FROM NEW.semester_id THEN
        RAISE EXCEPTION 'commitment %: semester % differs from its source''s semester %', NEW.id, NEW.semester_id, v_semester
            USING ERRCODE = 'GN001', CONSTRAINT = 'commitment_semester_consistent';
    END IF;
    IF v_faculty_ok IS NOT TRUE THEN
        RAISE EXCEPTION 'commitment %: faculty % does not match its source', NEW.id, NEW.faculty_id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'commitment_faculty_consistent';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER commitment_source_consistent
    BEFORE INSERT OR UPDATE OF semester_id, faculty_id, occurrence_id, booking_id, proposal_id, source_kind
    ON genesis.commitment
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_commitment_source_consistent();

GRANT EXECUTE ON FUNCTION genesis.tg_commitment_source_consistent() TO genesis_api, genesis_worker;
