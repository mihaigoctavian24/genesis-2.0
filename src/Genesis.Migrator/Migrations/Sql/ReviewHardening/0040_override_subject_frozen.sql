-- A decided force-majeure override keeps what it covers. The coverage check runs only on commitment writes, so an
-- edit of an approved (or revocation_pending) override's subject, type or semester would leave the commitments that
-- rely on it uncovered with nothing re-validating them. Once the status leaves 'requested', those columns are frozen;
-- a different coverage is a new request.
-- The guard function is replaced (same name, same SECURITY DEFINER settings) and its trigger now fires on every
-- UPDATE, not only on UPDATE OF status.

CREATE OR REPLACE FUNCTION genesis.tg_override_revoke_guard() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
BEGIN
    IF OLD.status <> 'requested' AND (NEW.subject IS DISTINCT FROM OLD.subject
                                      OR NEW.override_type IS DISTINCT FROM OLD.override_type
                                      OR NEW.semester_id IS DISTINCT FROM OLD.semester_id) THEN
        RAISE EXCEPTION 'override % is %; its subject, type and semester are frozen', OLD.id, OLD.status
            USING ERRCODE = 'check_violation', CONSTRAINT = 'constraint_override_subject_frozen';
    END IF;
    IF NEW.status IN ('revoked','rejected') AND EXISTS (
        SELECT 1 FROM genesis.commitment c WHERE c.override_id = NEW.id AND c.status <> 'cancelled') THEN
        RAISE EXCEPTION 'override % still covers active commitments', NEW.id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'constraint_override_in_use';
    END IF;
    RETURN NEW;
END $$;

DROP TRIGGER constraint_override_revoke_guard ON genesis.constraint_override;

CREATE TRIGGER constraint_override_revoke_guard
    BEFORE UPDATE ON genesis.constraint_override
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_override_revoke_guard();
