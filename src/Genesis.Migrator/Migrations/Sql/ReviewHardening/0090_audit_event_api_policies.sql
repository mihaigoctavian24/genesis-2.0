-- genesis_api no longer writes audit_event through the permissive api_all policy: rows that look as if they came
-- from the worker (actor_kind 'worker', context 'run') or from the retention job (context 'retention') are refused.
-- The worker writes its own rows through audit_worker_insert (0430); the retention job runs as the migrator, which
-- owns the table and is not subject to row-level security. genesis_api holds no UPDATE or DELETE on the table
-- (0440), so reading and inserting are the only policies it needs. Policy counts: 84 in total, 55 named api_all.

DROP POLICY api_all ON genesis.audit_event;

CREATE POLICY audit_read ON genesis.audit_event FOR SELECT TO genesis_api USING (true);
CREATE POLICY audit_insert ON genesis.audit_event FOR INSERT TO genesis_api
    WITH CHECK (actor_kind <> 'worker' AND context NOT IN ('run', 'retention'));
