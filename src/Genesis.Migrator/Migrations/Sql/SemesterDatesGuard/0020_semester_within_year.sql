-- A semester lies inside its academic year (SRS-CAL-02): start_date >= the year's start_date and end_date <= its
-- end_date. The API already refused such a semester; the database now refuses it too, from both sides.
--
--   1. semester_within_year (on semester): an insert, or an update of the year or of a date, locks the year row
--      FOR SHARE and checks the semester against the dates read under that lock. FOR SHARE conflicts with the
--      FOR NO KEY UPDATE of a change to the year's dates, so the two serialise in either order; the foreign-key check
--      alone takes FOR KEY SHARE, which does not.
--   2. academic_year_semesters_within (on academic_year): a change that narrows the year re-reads its semesters in a
--      new statement, after the row lock of the update, so it sees every semester committed while it waited.
-- Both refuse with check_violation and constraint semester_within_year, which the API reports as 422 validation.failed.
--
-- Both functions are SECURITY INVOKER: the API role reads and may lock academic_year rows (it holds UPDATE on the table
-- and the api_all policy), and the owner is not subject to row-level security. A trigger function needs no EXECUTE
-- grant to fire, and PUBLIC holds none (bootstrap's default privileges revoke it).

DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM genesis.semester s JOIN genesis.academic_year y ON y.id = s.academic_year_id
        WHERE s.start_date < y.start_date OR s.end_date > y.end_date) THEN
        RAISE EXCEPTION 'a semester lies outside its academic year; correct it before this migration'
            USING ERRCODE = 'check_violation', CONSTRAINT = 'semester_within_year';
    END IF;
END $$;

CREATE FUNCTION genesis.tg_semester_within_year() RETURNS trigger
    LANGUAGE plpgsql SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_start date;
    v_end   date;
BEGIN
    SELECT y.start_date, y.end_date INTO v_start, v_end
        FROM genesis.academic_year y WHERE y.id = NEW.academic_year_id FOR SHARE;
    -- A missing year is left to semester_year_fk.
    IF FOUND AND (NEW.start_date < v_start OR NEW.end_date > v_end) THEN
        RAISE EXCEPTION 'semester % (% to %) lies outside its academic year (% to %)',
            NEW.id, NEW.start_date, NEW.end_date, v_start, v_end
            USING ERRCODE = 'check_violation', CONSTRAINT = 'semester_within_year';
    END IF;
    RETURN NEW;
END $$;

COMMENT ON FUNCTION genesis.tg_semester_within_year() IS
    'Refuses a semester whose dates leave its academic year; locks the year row FOR SHARE so it serialises with a change of the year''s dates.';

CREATE TRIGGER semester_within_year BEFORE INSERT OR UPDATE OF academic_year_id, start_date, end_date ON genesis.semester
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_semester_within_year();

CREATE FUNCTION genesis.tg_academic_year_semesters_within() RETURNS trigger
    LANGUAGE plpgsql SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
BEGIN
    -- Waits for any semester writer holding FOR SHARE on the row; the check below then runs on a fresh snapshot.
    PERFORM 1 FROM genesis.academic_year y WHERE y.id = OLD.id FOR NO KEY UPDATE;
    IF EXISTS (
        SELECT 1 FROM genesis.semester s
        WHERE s.academic_year_id = OLD.id AND (s.start_date < NEW.start_date OR s.end_date > NEW.end_date)) THEN
        RAISE EXCEPTION 'academic year % (%) cannot end before or start after one of its semesters', OLD.label, OLD.id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'semester_within_year';
    END IF;
    RETURN NEW;
END $$;

COMMENT ON FUNCTION genesis.tg_academic_year_semesters_within() IS
    'Refuses a change of an academic year''s dates that would leave one of its semesters outside the year.';

CREATE TRIGGER academic_year_semesters_within BEFORE UPDATE OF start_date, end_date ON genesis.academic_year
    FOR EACH ROW WHEN (NEW.start_date > OLD.start_date OR NEW.end_date < OLD.end_date)
    EXECUTE FUNCTION genesis.tg_academic_year_semesters_within();
