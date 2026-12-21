-- Meeting series (the engine's gene) and their placements in a version.

CREATE TABLE genesis.meeting_series (
    id               uuid PRIMARY KEY,
    section_id       uuid NOT NULL REFERENCES genesis.component_section(id) ON DELETE CASCADE,
    ordinal          smallint NOT NULL CHECK (ordinal >= 1),
    week_pattern     text NOT NULL CHECK (week_pattern IN ('weekly','biweekly','custom')),
    parity           text NOT NULL DEFAULT 'free' CHECK (parity IN ('free','odd','even')),
    fixed_week_mask  bigint CHECK (fixed_week_mask > 0),
    duration_minutes smallint NOT NULL CHECK (duration_minutes > 0 AND duration_minutes % 5 = 0),
    anchor_status    text NOT NULL DEFAULT 'none'
                     CHECK (anchor_status IN ('none','pending_confirmation','anchored')),
    retired_at       timestamptz,
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    -- logical identity of the series in its section: keeps placements across regeneration
    CONSTRAINT meeting_series_ordinal_uk UNIQUE (section_id, ordinal),
    CONSTRAINT meeting_series_mask_ck CHECK ((week_pattern = 'custom') = (fixed_week_mask IS NOT NULL)),
    CONSTRAINT meeting_series_parity_ck CHECK (week_pattern = 'biweekly' OR parity = 'free'),
    CONSTRAINT meeting_series_anchor_ck CHECK (retired_at IS NULL OR anchor_status = 'none')
);
CREATE INDEX meeting_series_section_idx ON genesis.meeting_series (section_id) WHERE retired_at IS NULL;
CREATE TRIGGER meeting_series_updated_at BEFORE UPDATE ON genesis.meeting_series
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

ALTER TABLE genesis.reconciliation_item
    ADD CONSTRAINT reconciliation_item_series_fk
    FOREIGN KEY (meeting_series_id) REFERENCES genesis.meeting_series(id);

CREATE TABLE genesis.placement (
    version_id        uuid NOT NULL,
    meeting_series_id uuid NOT NULL REFERENCES genesis.meeting_series(id),
    faculty_id        uuid NOT NULL,
    day_of_week       smallint NOT NULL CHECK (day_of_week BETWEEN 1 AND 7),
    start_time        time(0) NOT NULL,
    duration_minutes  smallint NOT NULL CHECK (duration_minutes > 0 AND duration_minutes % 5 = 0),
    room_id           uuid NOT NULL REFERENCES genesis.room(id),
    week_mask         bigint NOT NULL,
    is_locked         boolean NOT NULL DEFAULT false,
    placed_by         text NOT NULL CHECK (placed_by IN ('ga','manual','solver','proposal','rebase','import')),
    updated_at        timestamptz NOT NULL DEFAULT now(),
    updated_by        uuid,
    -- a series has at most one placement per version
    PRIMARY KEY (version_id, meeting_series_id),
    -- the placement's faculty is the version's faculty (used by RLS)
    FOREIGN KEY (version_id, faculty_id) REFERENCES genesis.timetable_version (id, faculty_id) ON DELETE CASCADE,
    -- non-null and without the sign bit (at most 63 weeks)
    CONSTRAINT placement_mask_ck CHECK (week_mask > 0),
    -- start time aligned to the 5-minute tick
    CONSTRAINT placement_tick_ck CHECK (extract(minute FROM start_time)::int % 5 = 0
                                        AND extract(second FROM start_time) = 0),
    -- the activity ends on the same day
    CONSTRAINT placement_same_day_ck CHECK (
        extract(hour FROM start_time) * 60 + extract(minute FROM start_time) + duration_minutes <= 1440)
);
CREATE INDEX placement_series_idx ON genesis.placement (meeting_series_id);
CREATE INDEX placement_room_idx   ON genesis.placement (version_id, room_id, day_of_week);

-- invariant: the mask lies within the offering's delivery period; placements change only in a draft.
-- Fails closed: a missing version or an incomplete series-to-period chain refuses the write.
CREATE FUNCTION genesis.tg_placement_guard() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_status    text;
    v_period    bigint;
    v_version   uuid := CASE WHEN TG_OP = 'DELETE' THEN OLD.version_id ELSE NEW.version_id END;
BEGIN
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

CREATE TRIGGER placement_guard
    BEFORE INSERT OR UPDATE OR DELETE ON genesis.placement
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_placement_guard();
