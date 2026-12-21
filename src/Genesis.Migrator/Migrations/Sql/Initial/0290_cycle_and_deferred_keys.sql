-- Foreign keys that close dependency cycles or point at a table created in a later file.
-- Keys written in the same transaction as the row they reference (published version, run result,
-- accepted proposal) are deferred to commit, so statement order inside that transaction is free.

ALTER TABLE genesis.timetable
    ADD CONSTRAINT timetable_published_version_fk
    FOREIGN KEY (published_version_id, faculty_id) REFERENCES genesis.timetable_version (id, faculty_id)
    DEFERRABLE INITIALLY DEFERRED;

ALTER TABLE genesis.generation_run
    ADD CONSTRAINT generation_run_base_version_fk
        FOREIGN KEY (base_version_id) REFERENCES genesis.timetable_version(id),
    ADD CONSTRAINT generation_run_result_version_fk
        FOREIGN KEY (result_version_id) REFERENCES genesis.timetable_version(id) DEFERRABLE INITIALLY DEFERRED;

ALTER TABLE genesis.conflict_thread
    ADD CONSTRAINT conflict_thread_accepted_fk
    FOREIGN KEY (accepted_proposal_id) REFERENCES genesis.conflict_proposal(id) DEFERRABLE INITIALLY DEFERRED;

ALTER TABLE genesis.booking
    ADD CONSTRAINT booking_thread_fk
    FOREIGN KEY (conflict_thread_id) REFERENCES genesis.conflict_thread(id);

ALTER TABLE genesis.app_user
    ADD CONSTRAINT app_user_invitation_fk
    FOREIGN KEY (invitation_id) REFERENCES genesis.user_invitation(id);
