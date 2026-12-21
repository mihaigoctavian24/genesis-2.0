-- Institution (single row) and faculties.

CREATE TABLE genesis.institution (
    id                    uuid PRIMARY KEY,
    name                  text NOT NULL,
    short_name            text NOT NULL,
    logo_url              text,
    time_zone             text NOT NULL DEFAULT 'Europe/Bucharest',
    default_language      text NOT NULL DEFAULT 'ro',
    allowed_email_domains text[] NOT NULL DEFAULT '{}',
    student_email_domains text[] NOT NULL DEFAULT '{}',
    settings              jsonb NOT NULL DEFAULT '{}',
    created_at            timestamptz NOT NULL DEFAULT now(),
    updated_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid,
    -- single-tenant: the one institution row has a fixed id
    CONSTRAINT institution_single_row_ck CHECK (id = '00000000-0000-0000-0000-000000000001'),
    CONSTRAINT institution_language_ck CHECK (default_language IN ('ro', 'en')),
    CONSTRAINT institution_settings_ck CHECK (jsonb_typeof(settings) = 'object'),
    -- each domain: lowercase, no '@', no whitespace, not empty, no NULL element (no subqueries in CHECK)
    CONSTRAINT institution_allowed_domains_ck CHECK (
        array_position(allowed_email_domains, NULL) IS NULL
        AND array_to_string(allowed_email_domains, ',') !~ '[A-Z@[:space:]]'
        AND '' <> ALL (allowed_email_domains)),
    CONSTRAINT institution_student_domains_ck CHECK (
        array_position(student_email_domains, NULL) IS NULL
        AND array_to_string(student_email_domains, ',') !~ '[A-Z@[:space:]]'
        AND '' <> ALL (student_email_domains)),
    CONSTRAINT institution_student_domains_subset_ck CHECK (student_email_domains <@ allowed_email_domains)
);
CREATE TRIGGER institution_updated_at BEFORE UPDATE ON genesis.institution
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.faculty (
    id               uuid PRIMARY KEY,
    short_code       text NOT NULL,
    name             text NOT NULL,
    name_en          text,
    color            text NOT NULL,
    home_building_id uuid,
    is_active        boolean NOT NULL DEFAULT true,
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    CONSTRAINT faculty_short_code_uk UNIQUE (short_code),
    CONSTRAINT faculty_color_ck CHECK (color ~ '^#[0-9A-Fa-f]{6}$')
);
CREATE TRIGGER faculty_updated_at BEFORE UPDATE ON genesis.faculty
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();
