-- Conflict threads, items, participants, messages, proposals, votes and watchers.
-- conflict_thread.accepted_proposal_id closes a dependency cycle; its constraint is added in 0290.

CREATE TABLE genesis.conflict_thread (
    id                        uuid PRIMARY KEY,
    semester_id               uuid NOT NULL REFERENCES genesis.semester(id),
    scope                     text NOT NULL CHECK (scope IN ('faculty','cross_faculty','university')),
    kind                      text NOT NULL CHECK (kind IN ('room','teacher','group','capacity','coupling','holiday','request')),
    origin                    text NOT NULL CHECK (origin IN ('publish_check','unavailability','booking',
                                                              'coupling_anchor','holiday','manual')),
    status                    text NOT NULL DEFAULT 'open'
                              CHECK (status IN ('open','voting','applying','escalated','overridden','resolved','cancelled','expired')),
    title                     text NOT NULL,
    owner_faculty_id          uuid REFERENCES genesis.faculty(id),
    dedupe_key                text NOT NULL,
    accepted_proposal_id      uuid,
    related_thread_id         uuid REFERENCES genesis.conflict_thread(id),
    booking_id                uuid REFERENCES genesis.booking(id),
    teacher_unavailability_id uuid REFERENCES genesis.teacher_unavailability(id),
    opened_by                 uuid REFERENCES genesis.app_user(id),
    opened_at                 timestamptz NOT NULL DEFAULT now(),
    due_at                    timestamptz NOT NULL,
    escalated_at              timestamptz,
    resolved_at               timestamptz,
    resolution_note           text,
    created_at                timestamptz NOT NULL DEFAULT now(),
    updated_at                timestamptz NOT NULL DEFAULT now(),
    created_by                uuid,
    CONSTRAINT conflict_thread_due_ck CHECK (due_at > opened_at),
    CONSTRAINT conflict_thread_resolved_ck CHECK ((status IN ('resolved','cancelled','expired')) = (resolved_at IS NOT NULL)),
    CONSTRAINT conflict_thread_accepted_ck CHECK (status <> 'resolved' OR accepted_proposal_id IS NOT NULL
                                                  OR origin = 'coupling_anchor' OR escalated_at IS NOT NULL)
);
-- grouping: one open thread per logical conflict
CREATE UNIQUE INDEX conflict_thread_open_uk ON genesis.conflict_thread (semester_id, dedupe_key)
    WHERE status NOT IN ('resolved','cancelled','expired');
CREATE INDEX conflict_thread_status_due ON genesis.conflict_thread (status, due_at)
    WHERE status IN ('open','voting','escalated');
CREATE TRIGGER conflict_thread_updated_at BEFORE UPDATE ON genesis.conflict_thread
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.conflict_proposal (
    id                      uuid PRIMARY KEY,
    thread_id               uuid NOT NULL REFERENCES genesis.conflict_thread(id) ON DELETE CASCADE,
    label                   text NOT NULL CHECK (label ~ '^[A-Z]{1,2}$'),
    author_kind             text NOT NULL CHECK (author_kind IN ('solver','participant','general_secretariat')),
    author_id               uuid REFERENCES genesis.app_user(id),
    action_type             text NOT NULL CHECK (action_type IN ('move','swap','change_room','split_weeks',
                                                                 'cancel_occurrence','substitute_teacher')),
    changes                 jsonb NOT NULL CHECK (jsonb_typeof(changes) = 'array'),
    affected_series_ids     uuid[] NOT NULL DEFAULT '{}',
    affected_occurrence_ids uuid[] NOT NULL DEFAULT '{}',
    affected_faculty_ids    uuid[] NOT NULL DEFAULT '{}',
    what_if                 jsonb,
    evaluated_state         text,
    status                  text NOT NULL DEFAULT 'valid'
                            CHECK (status IN ('valid','invalid','accepted','applied','withdrawn','superseded')),
    invalid_reason          text,
    applied_at              timestamptz,
    created_at              timestamptz NOT NULL DEFAULT now(),
    updated_at              timestamptz NOT NULL DEFAULT now(),
    created_by              uuid,
    CONSTRAINT conflict_proposal_label_uk UNIQUE (thread_id, label),
    CONSTRAINT conflict_proposal_author_ck CHECK ((author_kind = 'solver') = (author_id IS NULL)),
    CONSTRAINT conflict_proposal_invalid_ck CHECK (status <> 'invalid' OR invalid_reason IS NOT NULL),
    CONSTRAINT conflict_proposal_applied_ck CHECK ((status = 'applied') = (applied_at IS NOT NULL)),
    -- a votable proposal has its what-if result saved
    CONSTRAINT conflict_proposal_whatif_ck CHECK (status NOT IN ('valid','accepted','applied') OR what_if IS NOT NULL)
);
CREATE INDEX conflict_proposal_series_gin ON genesis.conflict_proposal USING gin (affected_series_ids);
CREATE TRIGGER conflict_proposal_updated_at BEFORE UPDATE ON genesis.conflict_proposal
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.conflict_item (
    id                uuid PRIMARY KEY,
    thread_id         uuid NOT NULL REFERENCES genesis.conflict_thread(id),
    role              text NOT NULL CHECK (role IN ('mover','blocker','affected')),
    meeting_series_id uuid REFERENCES genesis.meeting_series(id),
    occurrence_id     uuid REFERENCES genesis.session_occurrence(id),
    -- commitment is created in 0270; its key is added there
    commitment_id     uuid,
    booking_id        uuid REFERENCES genesis.booking(id),
    faculty_id        uuid REFERENCES genesis.faculty(id),
    weeks_mask        bigint CHECK (weeks_mask > 0),
    created_at        timestamptz NOT NULL DEFAULT now(),
    updated_at        timestamptz NOT NULL DEFAULT now(),
    created_by        uuid,
    CONSTRAINT conflict_item_object_ck CHECK (
        num_nonnulls(meeting_series_id, occurrence_id, commitment_id, booking_id) >= 1)
);
CREATE INDEX conflict_item_thread_idx ON genesis.conflict_item (thread_id);
CREATE TRIGGER conflict_item_updated_at BEFORE UPDATE ON genesis.conflict_item
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.conflict_participant (
    thread_id    uuid NOT NULL REFERENCES genesis.conflict_thread(id),
    user_id      uuid NOT NULL REFERENCES genesis.app_user(id),
    role         text NOT NULL CHECK (role IN ('owner','affected','approver','observer')),
    faculty_id   uuid REFERENCES genesis.faculty(id),
    must_accept  boolean NOT NULL,
    joined_at    timestamptz NOT NULL DEFAULT now(),
    last_read_at timestamptz,
    created_at   timestamptz NOT NULL DEFAULT now(),
    updated_at   timestamptz NOT NULL DEFAULT now(),
    created_by   uuid,
    PRIMARY KEY (thread_id, user_id),
    CONSTRAINT conflict_participant_observer_ck CHECK (role <> 'observer' OR NOT must_accept)
);
CREATE TRIGGER conflict_participant_updated_at BEFORE UPDATE ON genesis.conflict_participant
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.conflict_message (
    id            uuid PRIMARY KEY,
    thread_id     uuid NOT NULL REFERENCES genesis.conflict_thread(id),
    -- NULL only for system messages or anonymized authors
    author_id     uuid REFERENCES genesis.app_user(id),
    kind          text NOT NULL CHECK (kind IN ('text','system','decision')),
    body          text NOT NULL,
    edited_at     timestamptz,
    anonymized_at timestamptz,
    created_at    timestamptz NOT NULL DEFAULT now(),
    updated_at    timestamptz NOT NULL DEFAULT now(),
    created_by    uuid
);
CREATE INDEX conflict_message_thread_idx ON genesis.conflict_message (thread_id, created_at);
CREATE TRIGGER conflict_message_updated_at BEFORE UPDATE ON genesis.conflict_message
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.conflict_proposal_vote (
    proposal_id uuid NOT NULL REFERENCES genesis.conflict_proposal(id),
    user_id     uuid NOT NULL REFERENCES genesis.app_user(id),
    decision    text NOT NULL CHECK (decision IN ('approve','reject')),
    comment     text,
    via         text NOT NULL DEFAULT 'app' CHECK (via IN ('app','email')),
    decided_at  timestamptz NOT NULL DEFAULT now(),
    created_at  timestamptz NOT NULL DEFAULT now(),
    updated_at  timestamptz NOT NULL DEFAULT now(),
    created_by  uuid,
    PRIMARY KEY (proposal_id, user_id)
);
CREATE TRIGGER conflict_proposal_vote_updated_at BEFORE UPDATE ON genesis.conflict_proposal_vote
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- thread watchers (the dean's office): activity notifications, no vote
CREATE TABLE genesis.conflict_thread_watcher (
    thread_id  uuid NOT NULL REFERENCES genesis.conflict_thread(id) ON DELETE CASCADE,
    user_id    uuid NOT NULL REFERENCES genesis.app_user(id),
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (thread_id, user_id)
);
