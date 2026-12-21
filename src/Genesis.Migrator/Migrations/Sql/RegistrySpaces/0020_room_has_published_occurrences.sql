-- Published-occurrence guard (D-11): a room that a published timetable version still uses from today on cannot be
-- deactivated, shrunk or retyped. The function runs with the caller's rights (SECURITY INVOKER); the API role reads
-- session_occurrence and timetable_version through USING (true) policies, so the answer covers every faculty. It is not
-- granted to genesis_worker: that role's read policy is narrower and would give false negatives.

CREATE FUNCTION genesis.room_has_published_occurrences(p_room uuid) RETURNS boolean
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
    SELECT EXISTS (
        SELECT 1
          FROM genesis.session_occurrence o
          JOIN genesis.timetable_version v ON v.id = o.version_id
         WHERE o.room_id = p_room
           AND v.status = 'published'
           AND o.status IN ('scheduled', 'moved', 'provisional')
           AND o.day >= current_date)
$$;

COMMENT ON FUNCTION genesis.room_has_published_occurrences(uuid) IS
    'True when a published timetable version has a scheduled, moved or provisional occurrence of the room today or later (D-11).';

REVOKE ALL ON FUNCTION genesis.room_has_published_occurrences(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION genesis.room_has_published_occurrences(uuid) TO genesis_api;
