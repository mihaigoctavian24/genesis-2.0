-- The two sides of an audience row in the database's second barrier (code review WR-C-07; D-23, D-24). The initiating faculty
-- proposes groups and withdraws them; the faculty of a group's programme decides on it. RegistryRls let either side insert,
-- update and delete with the same condition, so a receiving faculty could attach its groups to any offering with any status, and
-- the initiating faculty could accept a cross-faculty group on behalf of the other faculty.
--
-- * insert and delete: only the initiating faculty; a group of a faculty outside the context enters as proposed;
-- * update: either side, on its own rows (unchanged), and a row trigger that keeps the key fixed and lets only the receiving
--   side move a row to accepted or rejected and only the initiating side move it back to proposed. A policy cannot compare the
--   old row with the new one, hence the trigger. It checks the API's role only: the installation, the seed and the jobs that
--   run as the table owner write without a request context.
--
-- Policy count unchanged (117), insert and delete are replaced.

DROP POLICY offering_audience_insert ON genesis.offering_audience;
CREATE POLICY offering_audience_insert ON genesis.offering_audience FOR INSERT TO genesis_api
    WITH CHECK (genesis.offering_faculty(offering_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[])
                AND (status = 'proposed'
                     OR genesis.group_faculty(student_group_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[])));

DROP POLICY offering_audience_delete ON genesis.offering_audience;
CREATE POLICY offering_audience_delete ON genesis.offering_audience FOR DELETE TO genesis_api
    USING (genesis.offering_faculty(offering_id) = ANY ((SELECT genesis.ctx_faculty_ids())::uuid[]));

CREATE FUNCTION genesis.tg_offering_audience_roles() RETURNS trigger
    LANGUAGE plpgsql SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_faculties uuid[];
BEGIN
    IF NEW.offering_id IS DISTINCT FROM OLD.offering_id OR NEW.student_group_id IS DISTINCT FROM OLD.student_group_id THEN
        RAISE EXCEPTION 'offering audience: the offering and the group of a row do not change'
            USING ERRCODE = 'check_violation', CONSTRAINT = 'offering_audience_key_fixed';
    END IF;
    IF current_user <> 'genesis_api' OR NEW.status IS NOT DISTINCT FROM OLD.status THEN
        RETURN NEW;
    END IF;
    v_faculties := genesis.ctx_faculty_ids();
    IF NEW.status IN ('accepted', 'rejected') AND NOT (genesis.group_faculty(NEW.student_group_id) = ANY (v_faculties)) THEN
        RAISE EXCEPTION 'offering audience: only the faculty of the group decides on it'
            USING ERRCODE = 'insufficient_privilege', CONSTRAINT = 'offering_audience_decided_by_receiver';
    END IF;
    IF NEW.status = 'proposed' AND NOT (genesis.offering_faculty(NEW.offering_id) = ANY (v_faculties)) THEN
        RAISE EXCEPTION 'offering audience: only the initiating faculty proposes a group again'
            USING ERRCODE = 'insufficient_privilege', CONSTRAINT = 'offering_audience_proposed_by_initiator';
    END IF;
    RETURN NEW;
END $$;

COMMENT ON FUNCTION genesis.tg_offering_audience_roles() IS
    'Keeps the key of an audience row fixed and lets each faculty make only its own transitions of the agreement (D-24).';

CREATE TRIGGER offering_audience_roles BEFORE UPDATE ON genesis.offering_audience
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_offering_audience_roles();
