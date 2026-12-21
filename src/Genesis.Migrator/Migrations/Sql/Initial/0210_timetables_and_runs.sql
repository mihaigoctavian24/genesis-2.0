-- Timetables, generation runs, versions, snapshots, job outbox and reconciliation items.
-- Keys that close a dependency cycle (timetable.published_version_id, generation_run.result_version_id)
-- are plain columns here; their constraints are added in 0290.

CREATE TABLE genesis.timetable (
    id                   uuid PRIMARY KEY,
    faculty_id           uuid NOT NULL REFERENCES genesis.faculty(id),
    semester_id          uuid NOT NULL REFERENCES genesis.semester(id),
    published_version_id uuid,
    -- the general secretariat's permission for a partial publish, consumed by the next publish
    partial_publish_granted_by uuid REFERENCES genesis.app_user(id),
    partial_publish_granted_at timestamptz,
    partial_publish_reason     text,
    created_at           timestamptz NOT NULL DEFAULT now(),
    updated_at           timestamptz NOT NULL DEFAULT now(),
    created_by           uuid,
    CONSTRAINT timetable_faculty_semester_uk UNIQUE (faculty_id, semester_id),
    CONSTRAINT timetable_id_faculty_uk UNIQUE (id, faculty_id),
    -- the permission is complete or absent; the reason is mandatory
    CONSTRAINT timetable_partial_publish_ck CHECK (
        (partial_publish_granted_at IS NULL AND partial_publish_granted_by IS NULL AND partial_publish_reason IS NULL)
        OR (partial_publish_granted_at IS NOT NULL AND partial_publish_granted_by IS NOT NULL
            AND length(btrim(partial_publish_reason)) >= 10))
);
CREATE TRIGGER timetable_updated_at BEFORE UPDATE ON genesis.timetable
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.generation_run (
    id                  uuid PRIMARY KEY,
    timetable_id        uuid NOT NULL,
    faculty_id          uuid NOT NULL,
    base_version_id     uuid,
    engine_profile_id   uuid REFERENCES genesis.engine_profile(id),
    mode                text NOT NULL DEFAULT 'generate' CHECK (mode IN ('generate','replan')),
    status              text NOT NULL DEFAULT 'queued'
                        CHECK (status IN ('queued','running','succeeded','failed','interrupted','cancelled')),
    ga_config           jsonb NOT NULL CHECK (jsonb_typeof(ga_config) = 'object'),
    seed                bigint NOT NULL,
    progress            jsonb,
    -- the first attempt plus at most three automatic retries
    attempt             smallint NOT NULL DEFAULT 0 CHECK (attempt BETWEEN 0 AND 4),
    hangfire_job_id     text,
    heartbeat_at        timestamptz,
    cancel_requested_at timestamptz,
    cancel_requested_by uuid REFERENCES genesis.app_user(id),
    result_version_id   uuid,
    error               jsonb,
    requested_by        uuid NOT NULL REFERENCES genesis.app_user(id),
    queued_at           timestamptz NOT NULL DEFAULT now(),
    started_at          timestamptz,
    finished_at         timestamptz,
    created_at          timestamptz NOT NULL DEFAULT now(),
    updated_at          timestamptz NOT NULL DEFAULT now(),
    created_by          uuid,
    FOREIGN KEY (timetable_id, faculty_id) REFERENCES genesis.timetable (id, faculty_id),
    CONSTRAINT generation_run_terminal_ck CHECK (
        (status IN ('succeeded','failed','cancelled')) = (finished_at IS NOT NULL)),
    CONSTRAINT generation_run_result_ck CHECK (status <> 'succeeded' OR result_version_id IS NOT NULL),
    -- failure reason: {code, message}, only for failed runs
    CONSTRAINT generation_run_error_ck CHECK (
        (status = 'failed') = (error IS NOT NULL)
        AND (error IS NULL OR (jsonb_typeof(error) = 'object' AND error ? 'code')))
);
CREATE INDEX generation_run_timetable_idx ON genesis.generation_run (timetable_id, queued_at DESC);
CREATE INDEX generation_run_active_idx ON genesis.generation_run (status, heartbeat_at)
    WHERE status IN ('queued','running','interrupted');
-- invariant I19: at most one active run per timetable
CREATE UNIQUE INDEX generation_run_one_active ON genesis.generation_run (timetable_id)
    WHERE status IN ('queued','running','interrupted');
CREATE TRIGGER generation_run_updated_at BEFORE UPDATE ON genesis.generation_run
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- job enqueues, written in the transaction that creates (or requeues) the run and
-- processed after commit by the dispatcher, which puts the job in Hangfire and marks the row
CREATE TABLE genesis.job_outbox (
    id              uuid PRIMARY KEY,
    run_id          uuid NOT NULL REFERENCES genesis.generation_run(id) ON DELETE CASCADE,
    queue           text NOT NULL DEFAULT 'generation' CHECK (queue IN ('generation','solver')),
    processed_at    timestamptz,
    hangfire_job_id text,
    attempts        smallint NOT NULL DEFAULT 0 CHECK (attempts >= 0),
    last_error      text,
    created_at      timestamptz NOT NULL DEFAULT now(),
    updated_at      timestamptz NOT NULL DEFAULT now(),
    created_by      uuid,
    -- a processed row has its Hangfire job; an unprocessed one has none
    CONSTRAINT job_outbox_processed_ck CHECK ((processed_at IS NULL) = (hangfire_job_id IS NULL))
);
-- at most one pending enqueue per run
CREATE UNIQUE INDEX job_outbox_run_pending_uk ON genesis.job_outbox (run_id) WHERE processed_at IS NULL;
CREATE INDEX job_outbox_pending ON genesis.job_outbox (created_at) WHERE processed_at IS NULL;
CREATE TRIGGER job_outbox_updated_at BEFORE UPDATE ON genesis.job_outbox
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

CREATE TABLE genesis.timetable_version (
    id                  uuid PRIMARY KEY,
    timetable_id        uuid NOT NULL,
    faculty_id          uuid NOT NULL,
    version_no          integer NOT NULL CHECK (version_no >= 1),
    label               text,
    status              text NOT NULL DEFAULT 'draft'
                        CHECK (status IN ('draft','candidate','published','superseded','discarded')),
    effective_from_week smallint NOT NULL DEFAULT 1 CHECK (effective_from_week BETWEEN 1 AND 63),
    source_run_id       uuid REFERENCES genesis.generation_run(id),
    based_on_version_id uuid REFERENCES genesis.timetable_version(id),
    hard_violations     integer CHECK (hard_violations >= 0),
    soft_penalty        numeric(14,3) CHECK (soft_penalty >= 0),
    perturbation        integer CHECK (perturbation >= 0),
    score_ui            numeric(5,2) CHECK (score_ui BETWEEN 0 AND 100),
    stats               jsonb NOT NULL DEFAULT '{}',
    needs_reconciliation boolean NOT NULL DEFAULT false,
    published_at        timestamptz,
    published_by        uuid REFERENCES genesis.app_user(id),
    created_at          timestamptz NOT NULL DEFAULT now(),
    updated_at          timestamptz NOT NULL DEFAULT now(),
    created_by          uuid,
    CONSTRAINT timetable_version_no_uk UNIQUE (timetable_id, version_no),
    CONSTRAINT timetable_version_id_faculty_uk UNIQUE (id, faculty_id),
    FOREIGN KEY (timetable_id, faculty_id) REFERENCES genesis.timetable (id, faculty_id),
    -- the displayed score exists only for feasible versions
    CONSTRAINT timetable_version_score_ck CHECK (
        score_ui IS NULL OR (hard_violations IS NOT NULL AND hard_violations = 0)),
    CONSTRAINT timetable_version_published_ck CHECK (
        status NOT IN ('published','superseded') OR published_at IS NOT NULL),
    -- an unreconciled draft cannot become a candidate
    CONSTRAINT timetable_version_reconciled_ck CHECK (status = 'draft' OR NOT needs_reconciliation)
);
-- invariant: one published version per timetable
CREATE UNIQUE INDEX timetable_version_one_published
    ON genesis.timetable_version (timetable_id) WHERE status = 'published';
CREATE INDEX timetable_version_run_idx ON genesis.timetable_version (source_run_id) WHERE source_run_id IS NOT NULL;
CREATE TRIGGER timetable_version_updated_at BEFORE UPDATE ON genesis.timetable_version
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- immutable input of a run (ADR-0004)
CREATE TABLE genesis.generation_snapshot (
    run_id         uuid PRIMARY KEY REFERENCES genesis.generation_run(id),
    schema_version smallint NOT NULL CHECK (schema_version >= 1),
    payload_gz     bytea NOT NULL,
    content_hash   text NOT NULL CHECK (content_hash ~ '^[0-9a-f]{64}$'),
    size_bytes     integer NOT NULL CHECK (size_bytes > 0),
    created_at     timestamptz NOT NULL DEFAULT now(),
    updated_at     timestamptz NOT NULL DEFAULT now(),
    created_by     uuid
);
-- already compressed: keep PostgreSQL from trying a second compression
ALTER TABLE genesis.generation_snapshot ALTER COLUMN payload_gz SET STORAGE EXTERNAL;
CREATE TRIGGER generation_snapshot_updated_at BEFORE UPDATE ON genesis.generation_snapshot
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- reconciliation list of a rebase; meeting_series is created in 0220, so its key is added there
CREATE TABLE genesis.reconciliation_item (
    version_id        uuid NOT NULL REFERENCES genesis.timetable_version(id),
    meeting_series_id uuid NOT NULL,
    base_placement    jsonb,
    ours              jsonb,
    theirs            jsonb,
    resolution        text NOT NULL DEFAULT 'pending'
                      CHECK (resolution IN ('pending','keep_ours','take_theirs','manual')),
    resolved_by       uuid REFERENCES genesis.app_user(id),
    resolved_at       timestamptz,
    created_at        timestamptz NOT NULL DEFAULT now(),
    updated_at        timestamptz NOT NULL DEFAULT now(),
    created_by        uuid,
    PRIMARY KEY (version_id, meeting_series_id),
    CONSTRAINT reconciliation_item_resolved_ck CHECK ((resolution = 'pending') = (resolved_at IS NULL))
);
CREATE TRIGGER reconciliation_item_updated_at BEFORE UPDATE ON genesis.reconciliation_item
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_set_updated_at();

-- next version number, allocated serialized per timetable (used by the API and the worker);
-- fails closed on an unknown timetable instead of returning 1
CREATE FUNCTION genesis.allocate_version_no(p_timetable uuid) RETURNS integer
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM genesis.timetable WHERE id = p_timetable) THEN
        RAISE EXCEPTION 'allocate_version_no: timetable % not found', p_timetable
            USING ERRCODE = 'foreign_key_violation';
    END IF;
    PERFORM pg_advisory_xact_lock(hashtext('version:' || p_timetable::text));
    RETURN (SELECT COALESCE(max(version_no), 0) + 1 FROM genesis.timetable_version
             WHERE timetable_id = p_timetable);
END $$;
