-- Force-majeure overrides, their approvals and the scheduling rules entered by secretariats.
-- constraint_override.conflict_thread_id and proposal_id point at tables from 0250.

CREATE TABLE genesis.constraint_override (
    id                    uuid PRIMARY KEY,
    semester_id           uuid NOT NULL REFERENCES genesis.semester(id),
    override_type         text NOT NULL CHECK (override_type IN ('group_overlap','capacity')),
    subject               jsonb NOT NULL,
    reason                text NOT NULL CHECK (length(btrim(reason)) >= 10),
    status                text NOT NULL DEFAULT 'requested'
                          CHECK (status IN ('requested','approved','rejected','revocation_pending','revoked')),
    requested_by          uuid NOT NULL REFERENCES genesis.app_user(id),
    requesting_faculty_id uuid NOT NULL REFERENCES genesis.faculty(id),
    approved_by           uuid REFERENCES genesis.app_user(id),
    decided_at            timestamptz,
    decision_note         text,
    decision_reason       text CHECK (decision_reason IN ('revalidation_failed','thread_cancelled','semester_archived')),
    revoked_by            uuid REFERENCES genesis.app_user(id),
    revoked_at            timestamptz,
    conflict_thread_id    uuid REFERENCES genesis.conflict_thread(id),
    proposal_id           uuid REFERENCES genesis.conflict_proposal(id),
    created_at            timestamptz NOT NULL DEFAULT now(),
    updated_at            timestamptz NOT NULL DEFAULT now(),
    created_by            uuid,
    -- a request on a proposal comes from a thread
    CONSTRAINT constraint_override_proposal_ck CHECK (proposal_id IS NULL OR conflict_thread_id IS NOT NULL),
    -- the subject has the shape of its type; a missing key yields false, not NULL
    CONSTRAINT constraint_override_subject_kind_ck CHECK (subject ->> 'kind' IS NOT DISTINCT FROM override_type),
    -- CASE fixes the evaluation order: the JSON type is checked before jsonb_array_length and the cast
    CONSTRAINT constraint_override_subject_ck CHECK (
        CASE
          WHEN jsonb_typeof(subject) IS DISTINCT FROM 'object'
            OR jsonb_typeof(subject -> 'series') IS DISTINCT FROM 'array'
            OR jsonb_typeof(subject -> 'weeks_mask') IS DISTINCT FROM 'number'
            OR (subject ->> 'weeks_mask') !~ '^[1-9][0-9]{0,18}$'  THEN false
          WHEN (subject ->> 'weeks_mask')::numeric > 9223372036854775807 THEN false
          WHEN override_type = 'group_overlap' THEN
               jsonb_array_length(subject -> 'series') = 2
               AND CASE WHEN jsonb_typeof(subject -> 'leaf_groups') = 'array'
                        THEN jsonb_array_length(subject -> 'leaf_groups') >= 1
                        ELSE false END
          WHEN override_type = 'capacity' THEN
               jsonb_array_length(subject -> 'series') = 1 AND subject ? 'room_id'
          ELSE false
        END),
    CONSTRAINT constraint_override_decision_ck CHECK (
        status IN ('requested') OR (decided_at IS NOT NULL)),
    -- a system decision is only a rejection; it has no approver
    CONSTRAINT constraint_override_system_ck CHECK (
        decision_reason IS NULL OR (status = 'rejected' AND approved_by IS NULL)),
    CONSTRAINT constraint_override_approved_ck CHECK (
        status NOT IN ('approved','revocation_pending','revoked') OR approved_by IS NOT NULL),
    CONSTRAINT constraint_override_revoked_ck CHECK ((status = 'revoked') = (revoked_at IS NOT NULL))
);
CREATE INDEX constraint_override_subject_gin ON genesis.constraint_override USING gin (subject jsonb_path_ops);
CREATE INDEX constraint_override_queue ON genesis.constraint_override (semester_id, status);
CREATE TRIGGER constraint_override_updated_at BEFORE UPDATE ON genesis.constraint_override
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- an override cannot be revoked or rejected while it covers active commitments
-- (genesis.commitment is created in 0270; plpgsql resolves it when the trigger fires)
CREATE FUNCTION genesis.tg_override_revoke_guard() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
BEGIN
    IF NEW.status IN ('revoked','rejected') AND EXISTS (
        SELECT 1 FROM genesis.commitment c WHERE c.override_id = NEW.id AND c.status <> 'cancelled') THEN
        RAISE EXCEPTION 'override % still covers active commitments', NEW.id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'constraint_override_in_use';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER constraint_override_revoke_guard
    BEFORE UPDATE OF status ON genesis.constraint_override
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_override_revoke_guard();

CREATE TABLE genesis.override_approval (
    override_id   uuid NOT NULL REFERENCES genesis.constraint_override(id),
    approver_role text NOT NULL CHECK (approver_role IN ('general_secretariat','dean_office')),
    faculty_id    uuid REFERENCES genesis.faculty(id),
    user_id       uuid NOT NULL REFERENCES genesis.app_user(id),
    decision      text NOT NULL CHECK (decision IN ('approved','rejected')),
    note          text,
    decided_at    timestamptz NOT NULL DEFAULT now(),
    created_at    timestamptz NOT NULL DEFAULT now(),
    updated_at    timestamptz NOT NULL DEFAULT now(),
    created_by    uuid,
    CONSTRAINT override_approval_uk UNIQUE NULLS NOT DISTINCT (override_id, approver_role, faculty_id),
    CONSTRAINT override_approval_faculty_ck CHECK ((approver_role = 'dean_office') = (faculty_id IS NOT NULL))
);
CREATE TRIGGER override_approval_updated_at BEFORE UPDATE ON genesis.override_approval
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.scheduling_rule (
    id               uuid PRIMARY KEY,
    semester_id      uuid NOT NULL REFERENCES genesis.semester(id),
    owner_faculty_id uuid NOT NULL REFERENCES genesis.faculty(id),
    target_kind      text NOT NULL CHECK (target_kind IN ('teacher','component','section','group','program','faculty')),
    -- polymorphic, resolved by target_kind
    target_id        uuid NOT NULL,
    rule_type        text NOT NULL CHECK (rule_type ~ '^[a-z][a-z_]*$'),
    params           jsonb NOT NULL DEFAULT '{}' CHECK (jsonb_typeof(params) = 'object'),
    strength         text NOT NULL CHECK (strength IN ('hard','soft')),
    weight           integer,
    is_active        boolean NOT NULL DEFAULT true,
    note             text,
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    -- NULL for hard rules; 1..1000 for soft ones
    CONSTRAINT scheduling_rule_weight_ck CHECK (
        (strength = 'hard' AND weight IS NULL) OR (strength = 'soft' AND weight BETWEEN 1 AND 1000))
);
CREATE INDEX scheduling_rule_semester_idx ON genesis.scheduling_rule (semester_id, owner_faculty_id) WHERE is_active;
CREATE INDEX scheduling_rule_target_idx ON genesis.scheduling_rule (target_kind, target_id);
CREATE TRIGGER scheduling_rule_updated_at BEFORE UPDATE ON genesis.scheduling_rule
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();
