-- Two semesters of the same academic year cannot overlap in dates (SRS-CAL-02). Both days of a semester are part of
-- it, so the range is closed ('[]'): a semester that ends on the day the next one starts overlaps it by that day.
-- Semesters of different years are not compared. The constraint covers every status, archived included.
-- The equality on academic_year_id needs btree_gist (installed in schema extensions by bootstrap, as for
-- commitment_no_overlap). Adding the constraint fails, and so stops the migration, if existing rows overlap.
-- A refusal is SQLSTATE 23P01 (exclusion_violation) with constraint semester_no_overlap; the API translates it to
-- 409 calendar.semester.overlaps, after checking the same rule itself.

ALTER TABLE genesis.semester
    ADD CONSTRAINT semester_no_overlap EXCLUDE USING gist (
        academic_year_id                       WITH =,
        daterange(start_date, end_date, '[]')  WITH &&
    );
