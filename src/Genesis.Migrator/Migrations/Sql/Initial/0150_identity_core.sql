-- Users, role assignments and student memberships, plus the foreign keys to app_user of earlier tables.
-- app_user.invitation_id gets its foreign key to user_invitation when that table is created.

CREATE TABLE genesis.app_user (
    id             uuid PRIMARY KEY,
    email          text NOT NULL,
    display_name   text NOT NULL,
    language       text NOT NULL DEFAULT 'ro',
    status         text NOT NULL DEFAULT 'active',
    status_reason  text,
    deactivated_at timestamptz,
    invitation_id  uuid,
    last_login_at  timestamptz,
    created_at     timestamptz NOT NULL DEFAULT now(),
    updated_at     timestamptz NOT NULL DEFAULT now(),
    created_by     uuid,
    CONSTRAINT app_user_language_ck CHECK (language IN ('ro', 'en')),
    CONSTRAINT app_user_status_ck CHECK (status IN ('active', 'suspended', 'deactivated')),
    CONSTRAINT app_user_deactivated_ck CHECK ((status = 'deactivated') = (deactivated_at IS NOT NULL))
);
CREATE UNIQUE INDEX app_user_email_uk ON genesis.app_user (lower(email));
CREATE TRIGGER app_user_updated_at BEFORE UPDATE ON genesis.app_user
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.role_assignment (
    id         uuid PRIMARY KEY,
    user_id    uuid NOT NULL,
    role       text NOT NULL,
    faculty_id uuid,
    program_id uuid,
    granted_by uuid,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid,
    CONSTRAINT role_assignment_user_fk FOREIGN KEY (user_id) REFERENCES genesis.app_user (id),
    CONSTRAINT role_assignment_faculty_fk FOREIGN KEY (faculty_id) REFERENCES genesis.faculty (id),
    CONSTRAINT role_assignment_program_fk FOREIGN KEY (program_id) REFERENCES genesis.program (id),
    CONSTRAINT role_assignment_granted_by_fk FOREIGN KEY (granted_by) REFERENCES genesis.app_user (id),
    CONSTRAINT role_assignment_scope_uk UNIQUE NULLS NOT DISTINCT (user_id, role, faculty_id, program_id),
    CONSTRAINT role_assignment_role_ck CHECK (
        role IN ('admin', 'general_secretariat', 'faculty_secretariat', 'dean_office', 'teacher', 'student')),
    -- faculty scope: required for faculty secretariat and dean office, forbidden for admin and general secretariat
    CONSTRAINT role_assignment_faculty_ck CHECK (
        CASE WHEN role IN ('faculty_secretariat', 'dean_office') THEN faculty_id IS NOT NULL
             WHEN role IN ('admin', 'general_secretariat') THEN faculty_id IS NULL
             ELSE true END)
);
CREATE TRIGGER role_assignment_updated_at BEFORE UPDATE ON genesis.role_assignment
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.student_membership (
    user_id          uuid NOT NULL,
    student_group_id uuid NOT NULL,
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    CONSTRAINT student_membership_pk PRIMARY KEY (user_id, student_group_id),
    CONSTRAINT student_membership_user_fk FOREIGN KEY (user_id) REFERENCES genesis.app_user (id),
    CONSTRAINT student_membership_group_fk FOREIGN KEY (student_group_id) REFERENCES genesis.student_group (id)
);
CREATE TRIGGER student_membership_updated_at BEFORE UPDATE ON genesis.student_membership
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- keys to app_user for tables created before app_user
ALTER TABLE genesis.teacher
    ADD CONSTRAINT teacher_user_fk FOREIGN KEY (user_id) REFERENCES genesis.app_user (id);
ALTER TABLE genesis.teacher_unavailability
    ADD CONSTRAINT teacher_unavailability_declared_by_fk FOREIGN KEY (declared_by) REFERENCES genesis.app_user (id);
ALTER TABLE genesis.offering_audience
    ADD CONSTRAINT offering_audience_requested_by_fk FOREIGN KEY (requested_by) REFERENCES genesis.app_user (id),
    ADD CONSTRAINT offering_audience_accepted_by_fk FOREIGN KEY (accepted_by) REFERENCES genesis.app_user (id);
