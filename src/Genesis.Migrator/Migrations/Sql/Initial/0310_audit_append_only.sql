-- audit_event is append-only for every role, the table owner included (D-18). Only the retention
-- context (genesis.context = 'retention') may change or delete rows, together with the archived semester.
-- Error code GN002 is a custom SQLSTATE.
--
-- Residual risk: the table owner can DISABLE TRIGGER, and any session can set genesis.context to
-- 'retention'; the second is harmless because the application roles hold no UPDATE/DELETE privilege on the table.
-- The retention job will therefore run through a SECURITY DEFINER function owned by the migrator role.

CREATE FUNCTION genesis.tg_audit_event_append_only() RETURNS trigger
    LANGUAGE plpgsql AS $$
BEGIN
    IF genesis.ctx_kind() = 'retention' THEN
        RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
    END IF;
    RAISE EXCEPTION 'audit_event is append-only'
        USING ERRCODE = 'GN002', CONSTRAINT = 'audit_event_append_only';
END $$;

CREATE TRIGGER audit_event_append_only BEFORE UPDATE OR DELETE ON genesis.audit_event
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_audit_event_append_only();
CREATE TRIGGER audit_event_no_truncate BEFORE TRUNCATE ON genesis.audit_event
    FOR EACH STATEMENT EXECUTE FUNCTION genesis.tg_audit_event_append_only();
