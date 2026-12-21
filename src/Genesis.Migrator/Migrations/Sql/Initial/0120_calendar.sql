-- Academic calendar: years, semesters, teaching weeks, delivery periods, exceptions, planning phases, time grids.

CREATE TABLE genesis.academic_year (
    id         uuid PRIMARY KEY,
    label      text NOT NULL,
    start_date date NOT NULL,
    end_date   date NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid,
    CONSTRAINT academic_year_label_uk UNIQUE (label),
    CONSTRAINT academic_year_label_ck CHECK (label ~ '^[0-9]{4}-[0-9]{4}$'),
    CONSTRAINT academic_year_dates_ck CHECK (end_date > start_date)
);
CREATE TRIGGER academic_year_updated_at BEFORE UPDATE ON genesis.academic_year
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.semester (
    id               uuid PRIMARY KEY,
    academic_year_id uuid NOT NULL,
    number           smallint NOT NULL,
    start_date       date NOT NULL,
    end_date         date NOT NULL,
    status           text NOT NULL DEFAULT 'setup',
    archived_at      timestamptz,
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    CONSTRAINT semester_year_fk FOREIGN KEY (academic_year_id) REFERENCES genesis.academic_year (id),
    CONSTRAINT semester_year_number_uk UNIQUE (academic_year_id, number),
    CONSTRAINT semester_number_ck CHECK (number IN (1, 2)),
    CONSTRAINT semester_dates_ck CHECK (end_date > start_date),
    CONSTRAINT semester_status_ck CHECK (status IN ('setup', 'planning', 'teaching', 'archived')),
    CONSTRAINT semester_archived_ck CHECK ((status = 'archived') = (archived_at IS NOT NULL))
);
CREATE TRIGGER semester_updated_at BEFORE UPDATE ON genesis.semester
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.teaching_week (
    semester_id uuid NOT NULL,
    week_no     smallint NOT NULL,
    monday      date NOT NULL,
    parity      text GENERATED ALWAYS AS (CASE WHEN week_no % 2 = 1 THEN 'odd' ELSE 'even' END) STORED,
    created_at  timestamptz NOT NULL DEFAULT now(),
    updated_at  timestamptz NOT NULL DEFAULT now(),
    created_by  uuid,
    CONSTRAINT teaching_week_pk PRIMARY KEY (semester_id, week_no),
    CONSTRAINT teaching_week_semester_fk FOREIGN KEY (semester_id) REFERENCES genesis.semester (id),
    CONSTRAINT teaching_week_monday_uk UNIQUE (semester_id, monday),
    CONSTRAINT teaching_week_no_ck CHECK (week_no BETWEEN 1 AND 63),
    CONSTRAINT teaching_week_monday_ck CHECK (extract(isodow FROM monday) = 1)
);
CREATE TRIGGER teaching_week_updated_at BEFORE UPDATE ON genesis.teaching_week
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.delivery_period (
    id          uuid PRIMARY KEY,
    semester_id uuid NOT NULL,
    code        text NOT NULL,
    label       text NOT NULL,
    first_week  smallint NOT NULL,
    last_week   smallint NOT NULL,
    week_mask   bigint NOT NULL,
    is_default  boolean NOT NULL DEFAULT false,
    created_at  timestamptz NOT NULL DEFAULT now(),
    updated_at  timestamptz NOT NULL DEFAULT now(),
    created_by  uuid,
    CONSTRAINT delivery_period_semester_fk FOREIGN KEY (semester_id) REFERENCES genesis.semester (id),
    -- target of the composite key of course_offering
    CONSTRAINT delivery_period_id_semester_uk UNIQUE (id, semester_id),
    CONSTRAINT delivery_period_code_uk UNIQUE (semester_id, code),
    CONSTRAINT delivery_period_code_ck CHECK (code ~ '^[A-Z][A-Z0-9_]{0,15}$'),
    CONSTRAINT delivery_period_weeks_ck CHECK (
        first_week BETWEEN 1 AND 63 AND last_week BETWEEN 1 AND 63 AND last_week >= first_week),
    CONSTRAINT delivery_period_mask_ck CHECK (week_mask > 0)
);
CREATE TRIGGER delivery_period_updated_at BEFORE UPDATE ON genesis.delivery_period
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.calendar_exception (
    id          uuid PRIMARY KEY,
    semester_id uuid NOT NULL,
    day         date NOT NULL,
    kind        text NOT NULL,
    faculty_id  uuid,
    note        text,
    created_at  timestamptz NOT NULL DEFAULT now(),
    updated_at  timestamptz NOT NULL DEFAULT now(),
    created_by  uuid,
    CONSTRAINT calendar_exception_semester_fk FOREIGN KEY (semester_id) REFERENCES genesis.semester (id),
    CONSTRAINT calendar_exception_faculty_fk FOREIGN KEY (faculty_id) REFERENCES genesis.faculty (id),
    -- one global exception per day, and one per faculty and day
    CONSTRAINT calendar_exception_day_uk UNIQUE NULLS NOT DISTINCT (semester_id, day, faculty_id),
    CONSTRAINT calendar_exception_kind_ck CHECK (kind IN ('holiday', 'no_teaching', 'makeup_day'))
);
CREATE TRIGGER calendar_exception_updated_at BEFORE UPDATE ON genesis.calendar_exception
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.planning_phase (
    semester_id uuid NOT NULL,
    phase_no    smallint NOT NULL,
    name        text NOT NULL,
    starts_on   date NOT NULL,
    ends_on     date NOT NULL,
    created_at  timestamptz NOT NULL DEFAULT now(),
    updated_at  timestamptz NOT NULL DEFAULT now(),
    created_by  uuid,
    CONSTRAINT planning_phase_pk PRIMARY KEY (semester_id, phase_no),
    CONSTRAINT planning_phase_semester_fk FOREIGN KEY (semester_id) REFERENCES genesis.semester (id),
    CONSTRAINT planning_phase_no_ck CHECK (phase_no BETWEEN 0 AND 5),
    CONSTRAINT planning_phase_dates_ck CHECK (ends_on >= starts_on)
);
CREATE TRIGGER planning_phase_updated_at BEFORE UPDATE ON genesis.planning_phase
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.time_grid (
    id           uuid PRIMARY KEY,
    name         text NOT NULL,
    tick_minutes smallint NOT NULL DEFAULT 5,
    day_window   jsonb NOT NULL,
    start_times  jsonb NOT NULL,
    created_at   timestamptz NOT NULL DEFAULT now(),
    updated_at   timestamptz NOT NULL DEFAULT now(),
    created_by   uuid,
    CONSTRAINT time_grid_name_uk UNIQUE (name),
    CONSTRAINT time_grid_tick_ck CHECK (tick_minutes IN (5, 10, 15)),
    CONSTRAINT time_grid_day_window_ck CHECK (jsonb_typeof(day_window) = 'object'),
    CONSTRAINT time_grid_start_times_ck CHECK (jsonb_typeof(start_times) = 'array')
);
CREATE TRIGGER time_grid_updated_at BEFORE UPDATE ON genesis.time_grid
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();
