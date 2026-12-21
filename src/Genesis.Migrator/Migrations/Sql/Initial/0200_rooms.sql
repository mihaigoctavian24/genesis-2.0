-- Rooms and divisible-room composition.

CREATE TABLE genesis.room (
    id                  uuid PRIMARY KEY,
    building_id         uuid NOT NULL REFERENCES genesis.building(id),
    number              text NOT NULL,
    name                text,
    floor               smallint NOT NULL,
    capacity            integer CHECK (capacity >= 0),
    room_type           text NOT NULL CHECK (room_type IN
                          ('amphitheatre','lecture_room','seminar','lab','computer_lab','studio','sport','virtual')),
    features            jsonb NOT NULL DEFAULT '{}' CHECK (jsonb_typeof(features) = 'object'),
    priority_faculty_id uuid REFERENCES genesis.faculty(id),
    booking_policy      text NOT NULL DEFAULT 'open' CHECK (booking_policy IN ('open','priority','restricted')),
    is_active           boolean NOT NULL DEFAULT true,
    created_at          timestamptz NOT NULL DEFAULT now(),
    updated_at          timestamptz NOT NULL DEFAULT now(),
    created_by          uuid,
    CONSTRAINT room_number_uk UNIQUE (building_id, number),
    -- a virtual room has no capacity; every physical room has one
    CONSTRAINT room_capacity_ck CHECK ((room_type = 'virtual') = (capacity IS NULL)),
    -- the priority and restricted policies need a priority faculty
    CONSTRAINT room_policy_ck CHECK (booking_policy = 'open' OR priority_faculty_id IS NOT NULL)
);
CREATE INDEX room_features_gin ON genesis.room USING gin (features jsonb_path_ops);
-- also validates features->>'pcs': a non-numeric value makes the insert fail
CREATE INDEX room_pcs_idx      ON genesis.room (((features ->> 'pcs')::integer)) WHERE features ? 'pcs';
CREATE INDEX room_search_idx   ON genesis.room (room_type, capacity) WHERE is_active;
CREATE INDEX room_name_trgm    ON genesis.room USING gin ((number || ' ' || coalesce(name, '')) gin_trgm_ops);
CREATE TRIGGER room_updated_at BEFORE UPDATE ON genesis.room
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.room_composition (
    whole_room_id uuid NOT NULL REFERENCES genesis.room(id) ON DELETE CASCADE,
    part_room_id  uuid NOT NULL REFERENCES genesis.room(id) ON DELETE CASCADE,
    created_at    timestamptz NOT NULL DEFAULT now(),
    updated_at    timestamptz NOT NULL DEFAULT now(),
    created_by    uuid,
    PRIMARY KEY (whole_room_id, part_room_id),
    CHECK (whole_room_id <> part_room_id)
);
CREATE TRIGGER room_composition_updated_at BEFORE UPDATE ON genesis.room_composition
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();
