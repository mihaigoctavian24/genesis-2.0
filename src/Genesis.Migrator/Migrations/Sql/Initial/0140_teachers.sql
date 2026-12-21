-- Teachers, their faculty affiliations and availability.
-- teacher.user_id and teacher_unavailability.declared_by get their foreign keys to app_user in 0150_identity_core.sql.

CREATE TABLE genesis.teacher (
    id                 uuid PRIMARY KEY,
    user_id            uuid,
    full_name          text NOT NULL,
    academic_title     text,
    email              text NOT NULL,
    primary_faculty_id uuid NOT NULL,
    department_id      uuid,
    employment         text NOT NULL,
    preferences        jsonb NOT NULL DEFAULT '{}',
    is_active          boolean NOT NULL DEFAULT true,
    created_at         timestamptz NOT NULL DEFAULT now(),
    updated_at         timestamptz NOT NULL DEFAULT now(),
    created_by         uuid,
    CONSTRAINT teacher_user_uk UNIQUE (user_id),
    CONSTRAINT teacher_primary_faculty_fk FOREIGN KEY (primary_faculty_id) REFERENCES genesis.faculty (id),
    CONSTRAINT teacher_department_fk FOREIGN KEY (department_id) REFERENCES genesis.department (id),
    CONSTRAINT teacher_employment_ck CHECK (employment IN ('tenured', 'associate', 'external')),
    CONSTRAINT teacher_preferences_ck CHECK (jsonb_typeof(preferences) = 'object')
);
CREATE UNIQUE INDEX teacher_email_uk ON genesis.teacher (lower(email));
CREATE INDEX teacher_name_trgm ON genesis.teacher USING gin (full_name gin_trgm_ops);
CREATE TRIGGER teacher_updated_at BEFORE UPDATE ON genesis.teacher
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.teacher_faculty_assignment (
    teacher_id uuid NOT NULL,
    faculty_id uuid NOT NULL,
    role       text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid,
    CONSTRAINT teacher_faculty_assignment_pk PRIMARY KEY (teacher_id, faculty_id),
    CONSTRAINT teacher_faculty_assignment_teacher_fk FOREIGN KEY (teacher_id) REFERENCES genesis.teacher (id),
    CONSTRAINT teacher_faculty_assignment_faculty_fk FOREIGN KEY (faculty_id) REFERENCES genesis.faculty (id),
    CONSTRAINT teacher_faculty_assignment_role_ck CHECK (role IN ('tenured', 'associate'))
);
CREATE TRIGGER teacher_faculty_assignment_updated_at BEFORE UPDATE ON genesis.teacher_faculty_assignment
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.teacher_availability (
    id          uuid PRIMARY KEY,
    teacher_id  uuid NOT NULL,
    semester_id uuid NOT NULL,
    day_of_week smallint NOT NULL,
    start_time  time NOT NULL,
    end_time    time NOT NULL,
    kind        text NOT NULL,
    week_mask   bigint,
    created_at  timestamptz NOT NULL DEFAULT now(),
    updated_at  timestamptz NOT NULL DEFAULT now(),
    created_by  uuid,
    CONSTRAINT teacher_availability_teacher_fk FOREIGN KEY (teacher_id) REFERENCES genesis.teacher (id),
    CONSTRAINT teacher_availability_semester_fk FOREIGN KEY (semester_id) REFERENCES genesis.semester (id),
    CONSTRAINT teacher_availability_day_ck CHECK (day_of_week BETWEEN 1 AND 7),
    CONSTRAINT teacher_availability_time_ck CHECK (end_time > start_time),
    CONSTRAINT teacher_availability_kind_ck CHECK (kind IN ('unavailable', 'avoid', 'preferred')),
    CONSTRAINT teacher_availability_mask_ck CHECK (week_mask IS NULL OR week_mask > 0)
);
CREATE TRIGGER teacher_availability_updated_at BEFORE UPDATE ON genesis.teacher_availability
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.teacher_unavailability (
    id          uuid PRIMARY KEY,
    teacher_id  uuid NOT NULL,
    semester_id uuid NOT NULL,
    during      tstzrange NOT NULL,
    reason      text,
    status      text NOT NULL DEFAULT 'declared',
    declared_by uuid NOT NULL,
    created_at  timestamptz NOT NULL DEFAULT now(),
    updated_at  timestamptz NOT NULL DEFAULT now(),
    created_by  uuid,
    CONSTRAINT teacher_unavailability_teacher_fk FOREIGN KEY (teacher_id) REFERENCES genesis.teacher (id),
    CONSTRAINT teacher_unavailability_semester_fk FOREIGN KEY (semester_id) REFERENCES genesis.semester (id),
    CONSTRAINT teacher_unavailability_during_ck CHECK (
        NOT isempty(during) AND NOT lower_inf(during) AND NOT upper_inf(during)),
    CONSTRAINT teacher_unavailability_status_ck CHECK (status IN ('declared', 'processing', 'resolved', 'withdrawn'))
);
CREATE INDEX teacher_unavailability_during_gist ON genesis.teacher_unavailability USING gist (teacher_id, during);
CREATE TRIGGER teacher_unavailability_updated_at BEFORE UPDATE ON genesis.teacher_unavailability
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- section_teacher is created in 0130 before teacher exists
ALTER TABLE genesis.section_teacher
    ADD CONSTRAINT section_teacher_teacher_fk FOREIGN KEY (teacher_id) REFERENCES genesis.teacher (id);
