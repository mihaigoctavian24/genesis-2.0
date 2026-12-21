-- The commitment registry: the only representation of resource occupancy (ADR-0005).

CREATE TABLE genesis.commitment (
    id            uuid PRIMARY KEY,
    resource_kind text NOT NULL CHECK (resource_kind IN ('room','teacher','group')),
    room_id       uuid REFERENCES genesis.room(id),
    teacher_id    uuid REFERENCES genesis.teacher(id),
    group_id      uuid REFERENCES genesis.student_group(id),
    resource_id   uuid GENERATED ALWAYS AS (COALESCE(room_id, teacher_id, group_id)) STORED,
    during        tstzrange NOT NULL,
    status        text NOT NULL CHECK (status IN ('held','confirmed','cancelled')),
    source_kind   text NOT NULL CHECK (source_kind IN ('occurrence','event','exam','maintenance','hold','proposal')),
    occurrence_id uuid REFERENCES genesis.session_occurrence(id),
    booking_id    uuid REFERENCES genesis.booking(id),
    proposal_id   uuid REFERENCES genesis.conflict_proposal(id),
    source_id     uuid GENERATED ALWAYS AS (COALESCE(occurrence_id, booking_id, proposal_id)) STORED,
    semester_id   uuid NOT NULL REFERENCES genesis.semester(id),
    faculty_id    uuid REFERENCES genesis.faculty(id),
    title         text,
    override_id   uuid REFERENCES genesis.constraint_override(id),
    expires_at    timestamptz,
    created_at    timestamptz NOT NULL DEFAULT now(),
    updated_at    timestamptz NOT NULL DEFAULT now(),
    created_by    uuid,
    cancelled_at  timestamptz,
    -- exactly one resource, the one named by resource_kind
    CONSTRAINT commitment_resource_ck CHECK (
        num_nonnulls(room_id, teacher_id, group_id) = 1
        AND (resource_kind <> 'room'    OR room_id    IS NOT NULL)
        AND (resource_kind <> 'teacher' OR teacher_id IS NOT NULL)
        AND (resource_kind <> 'group'   OR group_id   IS NOT NULL)),
    -- exactly one source, consistent with source_kind
    CONSTRAINT commitment_source_ck CHECK (
        num_nonnulls(occurrence_id, booking_id, proposal_id) = 1
        AND ((source_kind = 'occurrence') = (occurrence_id IS NOT NULL))
        AND ((source_kind = 'proposal')   = (proposal_id   IS NOT NULL))),
    -- a proposal's place is only held: on approval the source moves to the occurrence
    CONSTRAINT commitment_proposal_held_ck CHECK (source_kind <> 'proposal' OR status <> 'confirmed'),
    -- half-open, non-empty, bounded intervals
    CONSTRAINT commitment_during_ck CHECK (
        NOT isempty(during) AND NOT lower_inf(during) AND NOT upper_inf(during)
        AND lower_inc(during) AND NOT upper_inc(during)),
    -- force majeure applies only to group overlaps
    CONSTRAINT commitment_override_group_ck CHECK (override_id IS NULL OR resource_kind = 'group'),
    CONSTRAINT commitment_cancelled_ck CHECK ((status = 'cancelled') = (cancelled_at IS NOT NULL)),
    -- a confirmed commitment no longer expires
    CONSTRAINT commitment_expiry_ck CHECK (status <> 'confirmed' OR expires_at IS NULL),
    -- central invariant: no active overlap on the same resource outside force majeure
    CONSTRAINT commitment_no_overlap EXCLUDE USING gist (
        resource_kind WITH =,
        resource_id   WITH =,
        during        WITH &&
    ) WHERE (status <> 'cancelled' AND override_id IS NULL)
);
CREATE INDEX commitment_active_gist ON genesis.commitment USING gist (resource_id, during)
    WHERE status <> 'cancelled';
CREATE INDEX commitment_override_gist ON genesis.commitment USING gist (group_id, during)
    WHERE override_id IS NOT NULL AND status <> 'cancelled';
CREATE INDEX commitment_semester_faculty ON genesis.commitment (semester_id, faculty_id, status);
CREATE INDEX commitment_occurrence_idx ON genesis.commitment (occurrence_id) WHERE occurrence_id IS NOT NULL;
CREATE INDEX commitment_booking_idx ON genesis.commitment (booking_id) WHERE booking_id IS NOT NULL;
CREATE INDEX commitment_proposal_idx ON genesis.commitment (proposal_id) WHERE proposal_id IS NOT NULL;
CREATE INDEX commitment_held_expiry ON genesis.commitment (expires_at) WHERE status = 'held' AND expires_at IS NOT NULL;
CREATE TRIGGER commitment_updated_at BEFORE UPDATE ON genesis.commitment
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

ALTER TABLE genesis.conflict_item
    ADD CONSTRAINT conflict_item_commitment_fk
    FOREIGN KEY (commitment_id) REFERENCES genesis.commitment(id);

-- group commitments are written only on leaf groups
CREATE FUNCTION genesis.tg_commitment_leaf_group() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
BEGIN
    -- fail closed: a group the function cannot see cannot be declared a leaf
    IF NOT EXISTS (SELECT 1 FROM genesis.student_group g WHERE g.id = NEW.group_id) THEN
        RAISE EXCEPTION 'commitment: group % not found', NEW.group_id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'commitment_leaf_group';
    END IF;
    IF EXISTS (SELECT 1 FROM genesis.student_group g WHERE g.parent_id = NEW.group_id) THEN
        RAISE EXCEPTION 'commitment: group % is not a leaf group', NEW.group_id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'commitment_leaf_group';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER commitment_leaf_group
    BEFORE INSERT OR UPDATE OF group_id ON genesis.commitment
    FOR EACH ROW WHEN (NEW.group_id IS NOT NULL)
    EXECUTE FUNCTION genesis.tg_commitment_leaf_group();

-- force majeure: every overlap involving a row with an override must be exactly the approved pair
CREATE FUNCTION genesis.tg_commitment_override_coverage() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
DECLARE
    r genesis.commitment%ROWTYPE;
    v_bad uuid;
BEGIN
    -- deferred constraint trigger: read the state at commit, not the state when the row was written
    SELECT * INTO r FROM genesis.commitment WHERE id = NEW.id;
    IF NOT FOUND OR r.status = 'cancelled' THEN
        RETURN NULL;
    END IF;
    -- fast path: a row without an override and without override neighbours is already covered by EXCLUDE
    IF r.override_id IS NULL AND NOT EXISTS (
        SELECT 1 FROM genesis.commitment o
         WHERE o.group_id = r.group_id AND o.override_id IS NOT NULL
           AND o.status <> 'cancelled' AND o.during && r.during AND o.id <> r.id) THEN
        RETURN NULL;
    END IF;
    -- LEFT JOIN on both occurrences: a commitment from a booking or from a proposal's held place
    -- (no occurrence) is covered by no override, so its overlap with an approved pair is a violation
    SELECT o.id INTO v_bad
      FROM genesis.commitment o
      LEFT JOIN genesis.session_occurrence so_r ON so_r.id = r.occurrence_id
      LEFT JOIN genesis.session_occurrence so_o ON so_o.id = o.occurrence_id
     WHERE o.group_id = r.group_id
       AND o.id <> r.id
       AND o.status <> 'cancelled'
       AND o.during && r.during
       AND (r.override_id IS NOT NULL OR o.override_id IS NOT NULL)
       AND NOT EXISTS (
           SELECT 1 FROM genesis.constraint_override co
            WHERE co.id IN (r.override_id, o.override_id)
              AND co.override_type = 'group_overlap'
              AND co.status IN ('approved','revocation_pending')
              AND co.semester_id = r.semester_id
              AND so_r.meeting_series_id IS NOT NULL
              AND so_o.meeting_series_id IS NOT NULL
              AND co.subject -> 'series' @> jsonb_build_array(so_r.meeting_series_id::text, so_o.meeting_series_id::text)
              AND ((co.subject ->> 'weeks_mask')::bigint & (1::bigint << (so_r.week_no - 1))) <> 0
              AND co.subject -> 'leaf_groups' @> jsonb_build_array(r.group_id::text))
     LIMIT 1;
    IF v_bad IS NOT NULL THEN
        RAISE EXCEPTION 'commitment % overlaps % without an approved override covering the pair', r.id, v_bad
            USING ERRCODE = 'exclusion_violation', CONSTRAINT = 'commitment_override_coverage';
    END IF;
    RETURN NULL;
END $$;

CREATE CONSTRAINT TRIGGER commitment_override_coverage
    AFTER INSERT OR UPDATE OF during, status, override_id, group_id ON genesis.commitment
    DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW WHEN (NEW.resource_kind = 'group')
    EXECUTE FUNCTION genesis.tg_commitment_override_coverage();

CREATE VIEW genesis.room_booking WITH (security_invoker = true) AS
    SELECT c.id, c.room_id, c.during, c.status, c.source_kind, c.occurrence_id, c.booking_id,
           c.proposal_id, c.semester_id, c.faculty_id, c.title, c.expires_at
      FROM genesis.commitment c
     WHERE c.resource_kind = 'room';
