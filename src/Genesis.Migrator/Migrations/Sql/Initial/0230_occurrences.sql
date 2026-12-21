-- Materialized occurrences of meeting series.

CREATE TABLE genesis.session_occurrence (
    id                     uuid PRIMARY KEY,
    meeting_series_id      uuid NOT NULL REFERENCES genesis.meeting_series(id),
    version_id             uuid NOT NULL,
    faculty_id             uuid NOT NULL,
    semester_id            uuid NOT NULL,
    week_no                smallint NOT NULL,
    day                    date NOT NULL,
    starts_at              timestamptz NOT NULL,
    ends_at                timestamptz NOT NULL,
    room_id                uuid NOT NULL REFERENCES genesis.room(id),
    substitute_teacher_id  uuid REFERENCES genesis.teacher(id),
    status                 text NOT NULL CHECK (status IN ('provisional','scheduled','moved','cancelled','holiday')),
    replaces_occurrence_id uuid REFERENCES genesis.session_occurrence(id),
    needs_review           boolean NOT NULL DEFAULT false,
    revision               smallint NOT NULL DEFAULT 0 CHECK (revision >= 0),
    cancel_reason          text,
    created_at             timestamptz NOT NULL DEFAULT now(),
    updated_at             timestamptz NOT NULL DEFAULT now(),
    created_by             uuid,
    FOREIGN KEY (version_id, faculty_id) REFERENCES genesis.timetable_version (id, faculty_id),
    FOREIGN KEY (semester_id, week_no) REFERENCES genesis.teaching_week (semester_id, week_no),
    CONSTRAINT session_occurrence_interval_ck CHECK (ends_at > starts_at),
    CONSTRAINT session_occurrence_replaces_ck CHECK (replaces_occurrence_id IS DISTINCT FROM id),
    CONSTRAINT session_occurrence_cancel_ck CHECK (status NOT IN ('cancelled','holiday') OR cancel_reason IS NOT NULL)
);
-- logical identity (series, week): at most one active occurrence
CREATE UNIQUE INDEX session_occurrence_active_uk
    ON genesis.session_occurrence (meeting_series_id, week_no)
    WHERE status IN ('provisional','scheduled');
CREATE INDEX session_occurrence_faculty_day ON genesis.session_occurrence (faculty_id, day);
CREATE INDEX session_occurrence_room_day    ON genesis.session_occurrence (room_id, day);
CREATE INDEX session_occurrence_review      ON genesis.session_occurrence (version_id) WHERE needs_review;
CREATE TRIGGER session_occurrence_updated_at BEFORE UPDATE ON genesis.session_occurrence
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();
