-- The published-use guard of a room (D-11), widened after the phase 5 review:
-- * "today" is the institution's date, not the session's (the API session runs in UTC, so between midnight and the offset
--   the guard read yesterday's occurrences);
-- * a confirmed or still-held event or exam booking that ends in the future also counts (SA-C-01): the organisers would
--   otherwise learn on the day that the room was deactivated, shrunk or retyped. Maintenance and plain holds do not count:
--   they never promise the room to anyone.
-- The signature and the grants are unchanged (CREATE OR REPLACE keeps them); the function still runs with the caller's
-- rights, and genesis_api reads session_occurrence, timetable_version and commitment through USING (true) policies.

CREATE OR REPLACE FUNCTION genesis.room_has_published_occurrences(p_room uuid) RETURNS boolean
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
    SELECT EXISTS (
        SELECT 1
          FROM genesis.session_occurrence o
          JOIN genesis.timetable_version v ON v.id = o.version_id
         WHERE o.room_id = p_room
           AND v.status = 'published'
           AND o.status IN ('scheduled', 'moved', 'provisional')
           AND o.day >= (now() AT TIME ZONE COALESCE((SELECT i.time_zone FROM genesis.institution i LIMIT 1), 'UTC'))::date)
        OR EXISTS (
        SELECT 1
          FROM genesis.commitment c
         WHERE c.resource_kind = 'room'
           AND c.room_id = p_room
           AND c.booking_id IS NOT NULL
           AND c.source_kind IN ('event', 'exam')
           AND c.status <> 'cancelled'
           AND NOT (c.status = 'held' AND COALESCE(c.expires_at <= now(), false))
           AND upper(c.during) > now())
$$;

COMMENT ON FUNCTION genesis.room_has_published_occurrences(uuid) IS
    'True when a published timetable version has a scheduled, moved or provisional occurrence of the room on the institution''s today or later, or a confirmed or unexpired held event or exam booking of the room ends in the future (D-11).';
