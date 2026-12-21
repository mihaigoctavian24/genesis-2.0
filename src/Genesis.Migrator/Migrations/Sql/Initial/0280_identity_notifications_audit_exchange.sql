-- Invitations, notifications, email outbox, action tokens, audit log, calendar feeds,
-- push subscriptions, import/export jobs and idempotency memory.

-- outbound email, transactional outbox
CREATE TABLE genesis.email_outbox (
    id                  uuid PRIMARY KEY,
    template            text NOT NULL,
    language            text NOT NULL CHECK (language IN ('ro','en')),
    to_user_id          uuid REFERENCES genesis.app_user(id),
    to_address          text NOT NULL,
    data                jsonb NOT NULL,
    delivery            text NOT NULL DEFAULT 'immediate' CHECK (delivery IN ('immediate','digest')),
    digest_date         date,
    status              text NOT NULL DEFAULT 'pending'
                        CHECK (status IN ('pending','sending','sent','retrying','failed','bounced','complained','cancelled')),
    attempts            smallint NOT NULL DEFAULT 0,
    next_attempt_at     timestamptz NOT NULL DEFAULT now(),
    last_error          text,
    provider_message_id text,
    correlation_id      uuid,
    sent_at             timestamptz,
    created_at          timestamptz NOT NULL DEFAULT now(),
    updated_at          timestamptz NOT NULL DEFAULT now(),
    created_by          uuid,
    CONSTRAINT email_outbox_digest_ck CHECK ((delivery = 'digest') = (digest_date IS NOT NULL))
);
CREATE UNIQUE INDEX email_outbox_provider_message_uk ON genesis.email_outbox (provider_message_id)
    WHERE provider_message_id IS NOT NULL;
CREATE INDEX email_outbox_due_idx ON genesis.email_outbox (next_attempt_at)
    WHERE status IN ('pending','retrying');
CREATE TRIGGER email_outbox_updated_at BEFORE UPDATE ON genesis.email_outbox
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.user_invitation (
    id               uuid PRIMARY KEY,
    email            text NOT NULL CHECK (email = lower(email) AND position('@' IN email) > 1),
    grants           jsonb NOT NULL CHECK (jsonb_typeof(grants) = 'array' AND jsonb_array_length(grants) > 0),
    invited_by       uuid REFERENCES genesis.app_user(id),
    status           text NOT NULL DEFAULT 'pending'
                     CHECK (status IN ('pending','accepted','expired','revoked')),
    expires_at       timestamptz NOT NULL DEFAULT now() + interval '14 days',
    accepted_user_id uuid REFERENCES genesis.app_user(id),
    accepted_at      timestamptz,
    revoked_by       uuid REFERENCES genesis.app_user(id),
    revoked_at       timestamptz,
    email_outbox_id  uuid REFERENCES genesis.email_outbox(id),
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    CONSTRAINT user_invitation_expiry_ck CHECK (expires_at > created_at),
    CONSTRAINT user_invitation_accepted_ck CHECK (
        (status = 'accepted') = (accepted_user_id IS NOT NULL AND accepted_at IS NOT NULL)),
    CONSTRAINT user_invitation_revoked_ck CHECK (status <> 'revoked' OR revoked_at IS NOT NULL)
);
COMMENT ON COLUMN genesis.user_invitation.invited_by IS
    'The inviting user; NULL = created by genesis-migrator init (no user exists yet).';
-- at most one pending invitation per address
CREATE UNIQUE INDEX user_invitation_pending_uk ON genesis.user_invitation (email) WHERE status = 'pending';
CREATE TRIGGER user_invitation_updated_at BEFORE UPDATE ON genesis.user_invitation
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.notification (
    id             uuid PRIMARY KEY,
    user_id        uuid NOT NULL REFERENCES genesis.app_user(id),
    type           text NOT NULL CHECK (type ~ '^[a-z][a-z0-9_]*\.[a-z][a-z0-9_]*$'),
    payload        jsonb NOT NULL CHECK (jsonb_typeof(payload) = 'object'),
    link           text,
    correlation_id uuid,
    read_at        timestamptz,
    created_at     timestamptz NOT NULL DEFAULT now(),
    updated_at     timestamptz NOT NULL DEFAULT now(),
    created_by     uuid
);
CREATE INDEX notification_unread_idx ON genesis.notification (user_id, created_at DESC) WHERE read_at IS NULL;
CREATE INDEX notification_user_idx ON genesis.notification (user_id, created_at DESC);
CREATE TRIGGER notification_updated_at BEFORE UPDATE ON genesis.notification
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.notification_preference (
    user_id    uuid NOT NULL REFERENCES genesis.app_user(id),
    type       text NOT NULL,
    in_app     boolean NOT NULL DEFAULT true,
    email_mode text NOT NULL CHECK (email_mode IN ('immediate','digest','off')),
    -- the API sets it: true for types whose email mode is immediate, otherwise false
    push       boolean NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    created_by uuid,
    PRIMARY KEY (user_id, type)
);
CREATE TRIGGER notification_preference_updated_at BEFORE UPDATE ON genesis.notification_preference
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.action_token (
    id                  uuid PRIMARY KEY,
    token_hash          bytea NOT NULL,
    recipient_user_id   uuid NOT NULL REFERENCES genesis.app_user(id),
    purpose             text NOT NULL CHECK (purpose IN ('vote','confirm_anchor','open_thread')),
    thread_id           uuid NOT NULL REFERENCES genesis.conflict_thread(id),
    proposal_id         uuid REFERENCES genesis.conflict_proposal(id),
    thread_state        text NOT NULL,
    expires_at          timestamptz NOT NULL,
    used_at             timestamptz,
    invalidated_at      timestamptz,
    invalidation_reason text,
    created_at          timestamptz NOT NULL DEFAULT now(),
    updated_at          timestamptz NOT NULL DEFAULT now(),
    created_by          uuid,
    CONSTRAINT action_token_hash_uk UNIQUE (token_hash),
    CONSTRAINT action_token_hash_ck CHECK (octet_length(token_hash) = 32),
    CONSTRAINT action_token_proposal_ck CHECK ((purpose = 'vote') = (proposal_id IS NOT NULL)),
    -- at most 7 days from issue
    CONSTRAINT action_token_expiry_ck CHECK (expires_at <= created_at + interval '7 days')
);
CREATE INDEX action_token_thread_idx ON genesis.action_token (thread_id);
CREATE TRIGGER action_token_updated_at BEFORE UPDATE ON genesis.action_token
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- audit log: own timestamp, no updated_at (append-only)
CREATE TABLE genesis.audit_event (
    id             uuid PRIMARY KEY,
    at             timestamptz NOT NULL DEFAULT now(),
    actor_id       uuid REFERENCES genesis.app_user(id),
    actor_kind     text NOT NULL CHECK (actor_kind IN ('user','system','worker')),
    on_behalf_of   uuid REFERENCES genesis.app_user(id),
    context        text NOT NULL DEFAULT 'user'
                   CHECK (context IN ('user','apply_proposal','escalation','override','run','system_job','retention')),
    context_ref    uuid,
    channel        text NOT NULL DEFAULT 'app' CHECK (channel IN ('app','email_token','system')),
    entity         text NOT NULL,
    entity_id      uuid NOT NULL,
    action         text NOT NULL,
    diff           jsonb,
    faculty_id     uuid REFERENCES genesis.faculty(id),
    semester_id    uuid REFERENCES genesis.semester(id),
    correlation_id uuid,
    CONSTRAINT audit_event_actor_ck CHECK (actor_kind <> 'user' OR actor_id IS NOT NULL)
);
CREATE INDEX audit_event_at_brin ON genesis.audit_event USING brin (at);
CREATE INDEX audit_event_entity_idx ON genesis.audit_event (entity, entity_id, at);

CREATE TABLE genesis.ics_feed (
    id               uuid PRIMARY KEY,
    token_hash       bytea NOT NULL,
    owner_user_id    uuid NOT NULL REFERENCES genesis.app_user(id),
    target_kind      text NOT NULL CHECK (target_kind IN ('user','teacher','room')),
    target_id        uuid,
    label            text,
    revoked_at       timestamptz,
    last_accessed_at timestamptz,
    access_count     bigint NOT NULL DEFAULT 0,
    created_at       timestamptz NOT NULL DEFAULT now(),
    updated_at       timestamptz NOT NULL DEFAULT now(),
    created_by       uuid,
    CONSTRAINT ics_feed_hash_uk UNIQUE (token_hash),
    CONSTRAINT ics_feed_hash_ck CHECK (octet_length(token_hash) = 32),
    -- target_id is NULL only for the personal feed
    CONSTRAINT ics_feed_target_ck CHECK ((target_kind = 'user') = (target_id IS NULL))
);
CREATE INDEX ics_feed_owner_idx ON genesis.ics_feed (owner_user_id);
CREATE TRIGGER ics_feed_updated_at BEFORE UPDATE ON genesis.ics_feed
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- one push subscription per device (ADR-0015)
CREATE TABLE genesis.push_subscription (
    id              uuid PRIMARY KEY,
    user_id         uuid NOT NULL REFERENCES genesis.app_user(id),
    endpoint        text NOT NULL,
    p256dh          text NOT NULL,
    auth            text NOT NULL,
    device_label    text,
    last_success_at timestamptz,
    created_at      timestamptz NOT NULL DEFAULT now(),
    updated_at      timestamptz NOT NULL DEFAULT now(),
    created_by      uuid,
    CONSTRAINT push_subscription_endpoint_uk UNIQUE (endpoint)
);
CREATE INDEX push_subscription_user_idx ON genesis.push_subscription (user_id);
CREATE TRIGGER push_subscription_updated_at BEFORE UPDATE ON genesis.push_subscription
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.exchange_job (
    id                  uuid PRIMARY KEY,
    direction           text NOT NULL CHECK (direction IN ('import','export')),
    kind                text NOT NULL CHECK (kind IN ('rooms','teachers','courses','curricula','groups','users',
                          'itc2019','ectt','timetable_pdf','timetable_xlsx','rooms_occupancy','overrides_report',
                          'reschedules_report','user_data','audit_events')),
    status              text NOT NULL CHECK (status IN ('uploaded','validating','validated','invalid','committing',
                          'committed','generating','ready','failed','expired')),
    faculty_id          uuid REFERENCES genesis.faculty(id),
    semester_id         uuid REFERENCES genesis.semester(id),
    parameters          jsonb NOT NULL DEFAULT '{}',
    -- the uploaded file is required for an import until it expires, then it is purged
    input_filename      text,
    input_file          bytea,
    result_file         bytea,
    result_content_type text,
    report              jsonb,
    row_count           integer,
    error_count         integer,
    requested_by        uuid NOT NULL REFERENCES genesis.app_user(id),
    finished_at         timestamptz,
    expires_at          timestamptz NOT NULL DEFAULT now() + interval '7 days',
    created_at          timestamptz NOT NULL DEFAULT now(),
    updated_at          timestamptz NOT NULL DEFAULT now(),
    created_by          uuid
);
CREATE INDEX exchange_job_expiry_idx ON genesis.exchange_job (expires_at);
CREATE INDEX exchange_job_requested_idx ON genesis.exchange_job (requested_by, created_at DESC);
CREATE TRIGGER exchange_job_updated_at BEFORE UPDATE ON genesis.exchange_job
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- idempotency keys, per user; only created_at and expires_at
CREATE TABLE genesis.idempotency_request (
    user_id             uuid NOT NULL,
    key                 text NOT NULL CHECK (length(key) BETWEEN 8 AND 128),
    method              text NOT NULL,
    path                text NOT NULL,
    request_hash        bytea NOT NULL,
    status              text NOT NULL CHECK (status IN ('in_progress','completed')),
    response_status     smallint,
    response_body       jsonb,
    response_location   text,
    created_at          timestamptz NOT NULL DEFAULT now(),
    expires_at          timestamptz NOT NULL DEFAULT now() + interval '24 hours',
    PRIMARY KEY (user_id, key),
    CONSTRAINT idempotency_request_response_ck CHECK ((status = 'completed') = (response_status IS NOT NULL))
);
CREATE INDEX idempotency_request_expiry_idx ON genesis.idempotency_request (expires_at);
