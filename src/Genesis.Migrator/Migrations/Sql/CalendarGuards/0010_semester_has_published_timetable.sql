-- Structural-lock check (D-26, UC-SG-01 *a): a semester whose calendar structure is frozen once any faculty has a
-- published or superseded timetable version. The function runs with the caller's rights (SECURITY INVOKER); the API
-- role reads timetable and timetable_version through USING (true) policies, so the answer covers every faculty.
-- It is not granted to genesis_worker: that role's read policy is narrower and would give false negatives.

CREATE FUNCTION genesis.semester_has_published_timetable(p_semester uuid) RETURNS boolean
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
    SELECT EXISTS (
        SELECT 1
          FROM genesis.timetable t
          JOIN genesis.timetable_version v ON v.timetable_id = t.id
         WHERE t.semester_id = p_semester
           AND v.status IN ('published', 'superseded'))
$$;

COMMENT ON FUNCTION genesis.semester_has_published_timetable(uuid) IS
    'True when any faculty has a published or superseded timetable version in the semester (D-26, UC-SG-01 *a); the calendar structure is then locked.';

GRANT EXECUTE ON FUNCTION genesis.semester_has_published_timetable(uuid) TO genesis_api;
