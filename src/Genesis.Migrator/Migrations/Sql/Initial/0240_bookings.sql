-- Bookings made by the general secretariat outside the timetable.
-- conflict_thread_id closes a dependency cycle; its constraint is added in 0290.

CREATE TABLE genesis.booking (
    id                    uuid PRIMARY KEY,
    semester_id           uuid NOT NULL REFERENCES genesis.semester(id),
    room_id               uuid NOT NULL REFERENCES genesis.room(id),
    kind                  text NOT NULL CHECK (kind IN ('event','exam','maintenance','hold')),
    title                 text NOT NULL,
    description           text,
    pattern_kind          text NOT NULL CHECK (pattern_kind IN ('single','weekly')),
    starts_at             timestamptz,
    ends_at               timestamptz,
    day_of_week           smallint CHECK (day_of_week BETWEEN 1 AND 7),
    start_time            time(0),
    end_time              time(0),
    week_mask             bigint CHECK (week_mask > 0),
    status                text NOT NULL DEFAULT 'requested'
                          CHECK (status IN ('requested','held','confirmed','pending_resolution',
                                            'rejected','cancelled','expired')),
    expires_at            timestamptz,
    requested_by          uuid NOT NULL REFERENCES genesis.app_user(id),
    requesting_faculty_id uuid REFERENCES genesis.faculty(id),
    decided_by            uuid REFERENCES genesis.app_user(id),
    decided_at            timestamptz,
    conflict_thread_id    uuid,
    created_at            timestamptz NOT NULL DEFAULT now(),
    updated_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid,
    -- NULLs are rejected explicitly: a CHECK evaluating to NULL counts as satisfied
    CONSTRAINT booking_single_ck CHECK (pattern_kind <> 'single'
        OR (starts_at IS NOT NULL AND ends_at IS NOT NULL AND ends_at > starts_at
            AND day_of_week IS NULL AND start_time IS NULL AND end_time IS NULL AND week_mask IS NULL)),
    CONSTRAINT booking_weekly_ck CHECK (pattern_kind <> 'weekly'
        OR (day_of_week IS NOT NULL AND start_time IS NOT NULL AND end_time IS NOT NULL
            AND end_time > start_time AND week_mask IS NOT NULL
            AND starts_at IS NULL AND ends_at IS NULL)),
    CONSTRAINT booking_held_ck CHECK (status <> 'held' OR expires_at IS NOT NULL)
);
CREATE INDEX booking_semester_room ON genesis.booking (semester_id, room_id);
CREATE INDEX booking_held_expiry ON genesis.booking (expires_at) WHERE status = 'held';
CREATE TRIGGER booking_updated_at BEFORE UPDATE ON genesis.booking
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();
