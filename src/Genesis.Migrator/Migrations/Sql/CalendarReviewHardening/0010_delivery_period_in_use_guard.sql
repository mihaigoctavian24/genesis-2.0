-- A delivery period used by a course offering cannot lose weeks (D-21), now enforced by the database and free of the
-- check-then-act race. The calendar API asked delivery_period_in_use() and then updated week_mask, but an offering
-- inserted concurrently by a writer that does not take the semester lock was invisible to the check until it
-- committed: its foreign-key check takes only FOR KEY SHARE on the period row, which does not conflict with the
-- FOR NO KEY UPDATE of a week_mask update, so both transactions committed and the offering pointed at a shrunk period.
--
-- Two row triggers close it on the period row itself:
--   1. course_offering_period_share: a writer that inserts an offering, or points one at another period, takes
--      FOR SHARE on the period row. FOR SHARE conflicts with FOR NO KEY UPDATE, so the writer and a concurrent
--      week_mask update of that period serialise, in either order.
--   2. delivery_period_shrink_guard: an update that removes weeks from week_mask locks the row (FOR NO KEY UPDATE,
--      waiting for any writer holding FOR SHARE), then checks for referencing offerings in a new statement, whose
--      snapshot sees every writer that committed while it waited. A used period is refused with check_violation
--      and constraint delivery_period_in_use; a period that only gains weeks is not checked.
-- Deleting a used period was already refused by course_offering_period_fk.
--
-- Both functions are SECURITY INVOKER: the API role reads course_offering and may lock delivery_period rows (it holds
-- UPDATE on the table and the api_all policy), and the owner is not subject to row-level security. A trigger function
-- needs no EXECUTE grant to fire, and PUBLIC holds none (bootstrap's default privileges revoke it).

CREATE FUNCTION genesis.tg_course_offering_period_share() RETURNS trigger
    LANGUAGE plpgsql SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
BEGIN
    PERFORM 1 FROM genesis.delivery_period p WHERE p.id = NEW.delivery_period_id FOR SHARE;
    RETURN NEW;
END $$;

COMMENT ON FUNCTION genesis.tg_course_offering_period_share() IS
    'Locks the delivery period of a new or re-pointed course offering FOR SHARE, so it serialises with a week_mask change of that period (D-21).';

CREATE TRIGGER course_offering_period_share BEFORE INSERT OR UPDATE OF delivery_period_id ON genesis.course_offering
    FOR EACH ROW EXECUTE FUNCTION genesis.tg_course_offering_period_share();

CREATE FUNCTION genesis.tg_delivery_period_shrink_guard() RETURNS trigger
    LANGUAGE plpgsql SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
BEGIN
    -- Waits for any offering writer holding FOR SHARE on the row; the check below then runs on a fresh snapshot.
    PERFORM 1 FROM genesis.delivery_period p WHERE p.id = OLD.id FOR NO KEY UPDATE;
    IF EXISTS (SELECT 1 FROM genesis.course_offering o WHERE o.delivery_period_id = OLD.id) THEN
        RAISE EXCEPTION 'delivery period % (%) is used by course offerings and cannot lose weeks', OLD.code, OLD.id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'delivery_period_in_use';
    END IF;
    RETURN NEW;
END $$;

COMMENT ON FUNCTION genesis.tg_delivery_period_shrink_guard() IS
    'Refuses a week_mask update that removes weeks from a delivery period referenced by a course offering (D-21).';

CREATE TRIGGER delivery_period_shrink_guard BEFORE UPDATE OF week_mask ON genesis.delivery_period
    FOR EACH ROW WHEN ((OLD.week_mask & ~NEW.week_mask) <> 0)
    EXECUTE FUNCTION genesis.tg_delivery_period_shrink_guard();
