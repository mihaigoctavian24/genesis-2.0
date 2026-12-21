-- Academic structure: departments, programs, student groups, courses, offerings, components, sections.
-- section_teacher.teacher_id is created here; its foreign key to teacher is added in 0140_teachers.sql.
-- offering_audience.requested_by / accepted_by get their foreign keys to app_user in 0150_identity_core.sql.

CREATE TABLE genesis.department (
    id              uuid PRIMARY KEY,
    code            text NOT NULL,
    name            text NOT NULL,
    name_en         text,
    home_faculty_id uuid,
    is_active       boolean NOT NULL DEFAULT true,
    created_at      timestamptz NOT NULL DEFAULT now(),
    updated_at      timestamptz NOT NULL DEFAULT now(),
    created_by      uuid,
    CONSTRAINT department_code_uk UNIQUE (code),
    CONSTRAINT department_code_ck CHECK (code ~ '^[A-Z][A-Z0-9_]{0,15}$'),
    CONSTRAINT department_home_faculty_fk FOREIGN KEY (home_faculty_id) REFERENCES genesis.faculty (id)
);
CREATE TRIGGER department_updated_at BEFORE UPDATE ON genesis.department
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.program (
    id             uuid PRIMARY KEY,
    faculty_id     uuid NOT NULL,
    code           text NOT NULL,
    name           text NOT NULL,
    cycle          text NOT NULL,
    language       text NOT NULL,
    study_form     text NOT NULL,
    calendar_mode  text NOT NULL,
    time_grid_id   uuid NOT NULL,
    duration_years smallint NOT NULL,
    is_active      boolean NOT NULL DEFAULT true,
    created_at     timestamptz NOT NULL DEFAULT now(),
    updated_at     timestamptz NOT NULL DEFAULT now(),
    created_by     uuid,
    CONSTRAINT program_faculty_fk FOREIGN KEY (faculty_id) REFERENCES genesis.faculty (id),
    CONSTRAINT program_time_grid_fk FOREIGN KEY (time_grid_id) REFERENCES genesis.time_grid (id),
    CONSTRAINT program_code_uk UNIQUE (faculty_id, code),
    CONSTRAINT program_cycle_ck CHECK (cycle IN ('bachelor', 'master', 'doctorate')),
    CONSTRAINT program_language_ck CHECK (language IN ('ro', 'en', 'fr', 'de')),
    CONSTRAINT program_study_form_ck CHECK (study_form IN ('full_time', 'part_time', 'distance')),
    CONSTRAINT program_calendar_mode_ck CHECK (calendar_mode IN ('standard', 'modular')),
    CONSTRAINT program_duration_ck CHECK (duration_years BETWEEN 1 AND 6)
);
CREATE TRIGGER program_updated_at BEFORE UPDATE ON genesis.program
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.student_group (
    id               uuid PRIMARY KEY,
    program_id       uuid NOT NULL,
    academic_year_id uuid NOT NULL,
    parent_id        uuid,
    kind             text NOT NULL,
    study_year       smallint NOT NULL,
    code             text NOT NULL,
    label            text NOT NULL,
    size             integer,
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    CONSTRAINT student_group_program_fk FOREIGN KEY (program_id) REFERENCES genesis.program (id),
    CONSTRAINT student_group_year_fk FOREIGN KEY (academic_year_id) REFERENCES genesis.academic_year (id),
    CONSTRAINT student_group_parent_fk FOREIGN KEY (parent_id) REFERENCES genesis.student_group (id),
    CONSTRAINT student_group_code_uk UNIQUE (program_id, academic_year_id, code),
    CONSTRAINT student_group_kind_ck CHECK (kind IN ('year', 'series', 'group', 'subgroup')),
    CONSTRAINT student_group_parent_ck CHECK ((parent_id IS NULL) = (kind = 'year')),
    CONSTRAINT student_group_study_year_ck CHECK (study_year BETWEEN 1 AND 6),
    CONSTRAINT student_group_size_ck CHECK (size >= 0)
);
CREATE TRIGGER student_group_updated_at BEFORE UPDATE ON genesis.student_group
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.course (
    id                   uuid PRIMARY KEY,
    owner_program_id     uuid NOT NULL,
    code                 text NOT NULL,
    name                 text NOT NULL,
    name_en              text,
    study_year           smallint NOT NULL,
    semester_no          smallint NOT NULL,
    ects                 smallint NOT NULL,
    nominal_weekly_hours jsonb NOT NULL,
    is_optional          boolean NOT NULL DEFAULT false,
    department_id        uuid,
    created_at           timestamptz NOT NULL DEFAULT now(),
    updated_at           timestamptz NOT NULL DEFAULT now(),
    created_by           uuid,
    CONSTRAINT course_owner_program_fk FOREIGN KEY (owner_program_id) REFERENCES genesis.program (id),
    CONSTRAINT course_department_fk FOREIGN KEY (department_id) REFERENCES genesis.department (id),
    CONSTRAINT course_code_uk UNIQUE (owner_program_id, code),
    CONSTRAINT course_study_year_ck CHECK (study_year BETWEEN 1 AND 6),
    CONSTRAINT course_semester_no_ck CHECK (semester_no IN (1, 2)),
    CONSTRAINT course_ects_ck CHECK (ects BETWEEN 0 AND 30),
    CONSTRAINT course_weekly_hours_ck CHECK (jsonb_typeof(nominal_weekly_hours) = 'object')
);
CREATE TRIGGER course_updated_at BEFORE UPDATE ON genesis.course
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.course_offering (
    id                    uuid PRIMARY KEY,
    course_id             uuid NOT NULL,
    semester_id           uuid NOT NULL,
    initiating_faculty_id uuid NOT NULL,
    delivery_period_id    uuid NOT NULL,
    status                text NOT NULL DEFAULT 'draft',
    created_at            timestamptz NOT NULL DEFAULT now(),
    updated_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid,
    CONSTRAINT course_offering_course_fk FOREIGN KEY (course_id) REFERENCES genesis.course (id),
    CONSTRAINT course_offering_semester_fk FOREIGN KEY (semester_id) REFERENCES genesis.semester (id),
    CONSTRAINT course_offering_faculty_fk FOREIGN KEY (initiating_faculty_id) REFERENCES genesis.faculty (id),
    -- the delivery period belongs to the same semester as the offering
    CONSTRAINT course_offering_period_fk FOREIGN KEY (delivery_period_id, semester_id)
        REFERENCES genesis.delivery_period (id, semester_id),
    CONSTRAINT course_offering_course_uk UNIQUE (course_id, semester_id),
    CONSTRAINT course_offering_status_ck CHECK (status IN ('draft', 'ready', 'cancelled'))
);
CREATE TRIGGER course_offering_updated_at BEFORE UPDATE ON genesis.course_offering
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.offering_audience (
    offering_id      uuid NOT NULL,
    student_group_id uuid NOT NULL,
    is_primary       boolean NOT NULL DEFAULT false,
    joint_type       text NOT NULL DEFAULT 'none',
    status           text NOT NULL DEFAULT 'accepted',
    requested_by     uuid,
    accepted_by      uuid,
    decided_at       timestamptz,
    comment          text,
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    CONSTRAINT offering_audience_pk PRIMARY KEY (offering_id, student_group_id),
    CONSTRAINT offering_audience_offering_fk FOREIGN KEY (offering_id) REFERENCES genesis.course_offering (id),
    CONSTRAINT offering_audience_group_fk FOREIGN KEY (student_group_id) REFERENCES genesis.student_group (id),
    CONSTRAINT offering_audience_joint_type_ck CHECK (joint_type IN ('none', 'intra_faculty', 'cross_faculty')),
    CONSTRAINT offering_audience_status_ck CHECK (status IN ('proposed', 'accepted', 'rejected')),
    -- only cross-faculty joint offerings need an agreement; all others are accepted
    CONSTRAINT offering_audience_agreement_ck CHECK (joint_type = 'cross_faculty' OR status = 'accepted'),
    -- a decided cross-faculty agreement carries the decision time
    CONSTRAINT offering_audience_decided_ck CHECK (
        joint_type <> 'cross_faculty' OR status = 'proposed' OR decided_at IS NOT NULL)
);
CREATE TRIGGER offering_audience_updated_at BEFORE UPDATE ON genesis.offering_audience
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.offering_component (
    id                  uuid PRIMARY KEY,
    offering_id         uuid NOT NULL,
    activity_type       text NOT NULL,
    total_sessions      smallint NOT NULL,
    session_minutes     smallint NOT NULL,
    audience_level      text NOT NULL,
    room_types          text[] NOT NULL,
    required_features   jsonb NOT NULL DEFAULT '{}',
    recurrence_policy   text NOT NULL DEFAULT 'derived',
    custom_week_mask    bigint,
    created_at          timestamptz NOT NULL DEFAULT now(),
    updated_at          timestamptz NOT NULL DEFAULT now(),
    created_by          uuid,
    CONSTRAINT offering_component_offering_fk FOREIGN KEY (offering_id) REFERENCES genesis.course_offering (id),
    CONSTRAINT offering_component_activity_uk UNIQUE (offering_id, activity_type),
    CONSTRAINT offering_component_activity_ck CHECK (activity_type IN ('lecture', 'seminar', 'lab', 'project')),
    CONSTRAINT offering_component_sessions_ck CHECK (total_sessions BETWEEN 1 AND 126),
    CONSTRAINT offering_component_minutes_ck CHECK (session_minutes > 0 AND session_minutes % 5 = 0),
    CONSTRAINT offering_component_level_ck CHECK (audience_level IN ('year', 'series', 'group', 'subgroup')),
    -- non-empty, every element one of the room types of room.room_type (no subquery)
    CONSTRAINT offering_component_room_types_ck CHECK (
        cardinality(room_types) > 0
        AND room_types <@ ARRAY['amphitheatre', 'lecture_room', 'seminar', 'lab', 'computer_lab', 'studio', 'sport', 'virtual']::text[]),
    CONSTRAINT offering_component_features_ck CHECK (jsonb_typeof(required_features) = 'object'),
    CONSTRAINT offering_component_recurrence_ck CHECK (recurrence_policy IN ('derived', 'weekly', 'biweekly', 'custom')),
    CONSTRAINT offering_component_mask_ck CHECK (
        (recurrence_policy = 'custom') = (custom_week_mask IS NOT NULL)
        AND (custom_week_mask IS NULL OR custom_week_mask > 0))
);
CREATE TRIGGER offering_component_updated_at BEFORE UPDATE ON genesis.offering_component
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.component_section (
    id                    uuid PRIMARY KEY,
    component_id          uuid NOT NULL,
    scheduling_faculty_id uuid NOT NULL,
    label                 text NOT NULL,
    expected_size         integer NOT NULL,
    created_at            timestamptz NOT NULL DEFAULT now(),
    updated_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid,
    CONSTRAINT component_section_component_fk FOREIGN KEY (component_id) REFERENCES genesis.offering_component (id),
    CONSTRAINT component_section_faculty_fk FOREIGN KEY (scheduling_faculty_id) REFERENCES genesis.faculty (id),
    CONSTRAINT component_section_label_uk UNIQUE (component_id, label),
    CONSTRAINT component_section_size_ck CHECK (expected_size >= 0)
);
CREATE TRIGGER component_section_updated_at BEFORE UPDATE ON genesis.component_section
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.section_group (
    section_id       uuid NOT NULL,
    student_group_id uuid NOT NULL,
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    CONSTRAINT section_group_pk PRIMARY KEY (section_id, student_group_id),
    CONSTRAINT section_group_section_fk FOREIGN KEY (section_id) REFERENCES genesis.component_section (id),
    CONSTRAINT section_group_group_fk FOREIGN KEY (student_group_id) REFERENCES genesis.student_group (id)
);
CREATE TRIGGER section_group_updated_at BEFORE UPDATE ON genesis.section_group
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.section_teacher (
    section_id uuid NOT NULL,
    teacher_id uuid NOT NULL,
    role       text NOT NULL DEFAULT 'main',
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid,
    CONSTRAINT section_teacher_pk PRIMARY KEY (section_id, teacher_id),
    CONSTRAINT section_teacher_section_fk FOREIGN KEY (section_id) REFERENCES genesis.component_section (id),
    CONSTRAINT section_teacher_role_ck CHECK (role IN ('main', 'assistant'))
);
CREATE TRIGGER section_teacher_updated_at BEFORE UPDATE ON genesis.section_teacher
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();
