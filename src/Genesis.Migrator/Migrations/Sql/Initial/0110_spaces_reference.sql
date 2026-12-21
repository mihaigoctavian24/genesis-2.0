-- Buildings and the room feature catalogue (rooms and the commitment register come later).

CREATE TABLE genesis.building (
    id         uuid PRIMARY KEY,
    code       text NOT NULL,
    name       text NOT NULL,
    address    text,
    geo        jsonb,
    is_active  boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid,
    CONSTRAINT building_code_uk UNIQUE (code),
    CONSTRAINT building_geo_ck CHECK (geo IS NULL OR jsonb_typeof(geo) = 'object')
);
CREATE TRIGGER building_updated_at BEFORE UPDATE ON genesis.building
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- faculty is created before building, so its home-building key is added here
ALTER TABLE genesis.faculty
    ADD CONSTRAINT faculty_home_building_fk FOREIGN KEY (home_building_id) REFERENCES genesis.building (id);

CREATE TABLE genesis.room_feature_definition (
    key           text PRIMARY KEY,
    label_ro      text NOT NULL,
    label_en      text NOT NULL,
    value_type    text NOT NULL,
    options       jsonb,
    is_filterable boolean NOT NULL DEFAULT true,
    sort_order    integer NOT NULL DEFAULT 0,
    created_at    timestamptz NOT NULL DEFAULT now(),
    updated_at    timestamptz NOT NULL DEFAULT now(),
    created_by    uuid,
    CONSTRAINT room_feature_definition_key_ck CHECK (key ~ '^[a-z][a-z0-9_]*$'),
    CONSTRAINT room_feature_definition_type_ck CHECK (value_type IN ('boolean', 'integer', 'enum', 'text')),
    CONSTRAINT room_feature_definition_options_ck CHECK (
        value_type <> 'enum' OR (options IS NOT NULL AND jsonb_typeof(options) = 'array'))
);
CREATE TRIGGER room_feature_definition_updated_at BEFORE UPDATE ON genesis.room_feature_definition
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();
