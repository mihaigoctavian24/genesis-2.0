-- Engine parameter profiles, owned by a faculty or by the institution (NULL owner).

CREATE TABLE genesis.engine_profile (
    id         uuid PRIMARY KEY,
    faculty_id uuid,
    name       text NOT NULL,
    mode       text NOT NULL,
    ga_config  jsonb NOT NULL,
    weights    jsonb NOT NULL,
    is_default boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid,
    CONSTRAINT engine_profile_faculty_fk FOREIGN KEY (faculty_id) REFERENCES genesis.faculty (id),
    CONSTRAINT engine_profile_name_uk UNIQUE NULLS NOT DISTINCT (faculty_id, name),
    CONSTRAINT engine_profile_mode_ck CHECK (mode IN ('generate', 'replan')),
    CONSTRAINT engine_profile_ga_config_ck CHECK (jsonb_typeof(ga_config) = 'object'),
    CONSTRAINT engine_profile_weights_ck CHECK (jsonb_typeof(weights) = 'object')
);
CREATE TRIGGER engine_profile_updated_at BEFORE UPDATE ON genesis.engine_profile
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();
