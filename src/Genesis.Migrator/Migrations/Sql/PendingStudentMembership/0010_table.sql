-- Pending student membership (ADR-0017 §4): a secretariat links an e-mail address that has no account yet to a
-- student group; when that address first signs in, the API creates the account and turns the row into a
-- student_membership, then deletes it. Rows are only inserted and deleted, so there is no updated_at.
-- The e-mail is stored lower-case so that the lookup on first sign-in is an equality.

CREATE TABLE genesis.pending_student_membership (
    email            text NOT NULL,
    student_group_id uuid NOT NULL,
    created_by       uuid,
    created_at       timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT pending_student_membership_pk PRIMARY KEY (email, student_group_id),
    CONSTRAINT pending_student_membership_email_ck CHECK (email = lower(email) AND position('@' IN email) > 1),
    CONSTRAINT pending_student_membership_group_fk FOREIGN KEY (student_group_id)
        REFERENCES genesis.student_group (id) ON DELETE CASCADE,
    CONSTRAINT pending_student_membership_creator_fk FOREIGN KEY (created_by) REFERENCES genesis.app_user (id)
);
CREATE INDEX pending_student_membership_group_ix ON genesis.pending_student_membership (student_group_id);

COMMENT ON TABLE genesis.pending_student_membership IS
    'Owner module: Identity. Student group links recorded by e-mail before the account exists (ADR-0017 section 4); consumed on first sign-in.';

ALTER TABLE genesis.pending_student_membership ENABLE ROW LEVEL SECURITY;
CREATE POLICY api_all ON genesis.pending_student_membership FOR ALL TO genesis_api USING (true) WITH CHECK (true);
GRANT SELECT, INSERT, UPDATE, DELETE ON genesis.pending_student_membership TO genesis_api;
