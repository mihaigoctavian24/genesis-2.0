-- Privileges of the application roles. One-time grants on the tables that exist now; there are deliberately no
-- default privileges in schema genesis, so a table added by a later migration has no access until that migration
-- grants it (a default grant would hand UPDATE/DELETE on audit_event to every new table's reader as well).
-- Nothing is granted to anon, authenticated or service_role.

-- PUBLIC holds EXECUTE on every new function by default; only the application roles get it, explicitly, below.
REVOKE EXECUTE ON ALL FUNCTIONS IN SCHEMA genesis FROM PUBLIC;

GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA genesis TO genesis_api;
REVOKE UPDATE, DELETE ON genesis.audit_event FROM genesis_api;
REVOKE UPDATE ON genesis.generation_snapshot FROM genesis_api;
GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA genesis TO genesis_api, genesis_worker;

GRANT SELECT ON genesis.generation_run, genesis.generation_snapshot, genesis.timetable,
                genesis.timetable_version, genesis.meeting_series TO genesis_worker;
GRANT UPDATE (status, attempt, progress, heartbeat_at, started_at, finished_at,
              result_version_id, error, updated_at) ON genesis.generation_run TO genesis_worker;
GRANT INSERT ON genesis.timetable_version, genesis.placement TO genesis_worker;
GRANT INSERT ON genesis.audit_event TO genesis_worker;
