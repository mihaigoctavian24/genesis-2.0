-- genesis_worker sees and changes only the run named by genesis.run_id and the rows that belong to it.
-- The version and placement insert policies are with the sensitive-table policies of their tables.

CREATE POLICY run_worker_read ON genesis.generation_run FOR SELECT TO genesis_worker
    USING (id = (SELECT genesis.ctx_run_id()));
CREATE POLICY run_worker_update ON genesis.generation_run FOR UPDATE TO genesis_worker
    USING (id = (SELECT genesis.ctx_run_id())) WITH CHECK (id = (SELECT genesis.ctx_run_id()));
CREATE POLICY snapshot_worker_read ON genesis.generation_snapshot FOR SELECT TO genesis_worker
    USING (run_id = (SELECT genesis.ctx_run_id()));
CREATE POLICY timetable_worker_read ON genesis.timetable FOR SELECT TO genesis_worker USING (true);
CREATE POLICY series_worker_read ON genesis.meeting_series FOR SELECT TO genesis_worker USING (true);
CREATE POLICY audit_worker_insert ON genesis.audit_event FOR INSERT TO genesis_worker
    WITH CHECK (actor_kind = 'worker' AND context = 'run' AND context_ref = (SELECT genesis.ctx_run_id()));
