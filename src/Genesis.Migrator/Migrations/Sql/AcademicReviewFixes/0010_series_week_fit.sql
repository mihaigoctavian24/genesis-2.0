-- The weeks and the length a placement of a meeting series may have (D-21, code review CR-A-01, WR-A-01). A placement's mask
-- lies within the delivery period of the series' offering and within the weeks of its pattern: a weekly series takes any week
-- of the period, a biweekly one with a fixed parity only the weeks of that parity, a biweekly one with a free parity the weeks
-- of one parity (either), a custom one only its own mask. Its length is the series' session length. Week w is bit w - 1, so
-- the odd weeks are the even bits.
--
-- placement_fits_series is the single predicate. The API asks it before it changes a series that something is placed on, so it
-- can name every series that would no longer fit, and the guards below ask it again on every write, so no other writer (the
-- import, a future job) can leave a placement that its series or its offering no longer allows.

CREATE FUNCTION genesis.placement_fits_series(
    p_week_mask bigint, p_duration integer, p_pattern text, p_parity text, p_fixed_mask bigint, p_duration_minutes integer, p_period bigint)
    RETURNS boolean
    LANGUAGE sql IMMUTABLE PARALLEL SAFE SET search_path = genesis, pg_temp AS $$
    SELECT p_week_mask IS NOT NULL AND p_period IS NOT NULL
       AND (p_week_mask & ~p_period) = 0
       AND p_duration = p_duration_minutes
       AND CASE p_pattern
               WHEN 'weekly' THEN true
               WHEN 'custom' THEN p_fixed_mask IS NOT NULL AND (p_week_mask & ~p_fixed_mask) = 0
               WHEN 'biweekly' THEN CASE p_parity
                   WHEN 'odd' THEN (p_week_mask & 3074457345618258602) = 0
                   WHEN 'even' THEN (p_week_mask & 6148914691236517205) = 0
                   ELSE (p_week_mask & 3074457345618258602) = 0 OR (p_week_mask & 6148914691236517205) = 0
               END
               ELSE false
           END
$$;

COMMENT ON FUNCTION genesis.placement_fits_series(bigint, integer, text, text, bigint, integer, bigint) IS
    'True when a placement of week_mask and duration fits a series of that pattern, parity, fixed mask and length in a period (D-21).';

-- The ids among p_series that a live placement (of a version that is not discarded), a dated occurrence or a reconciliation item
-- refers to. A discarded version is gone for every reader, so its placements do not hold a series. Reads the tables of other
-- modules, hence a function: Academic asks it without mapping them.
CREATE FUNCTION genesis.meeting_series_in_use(p_series uuid[]) RETURNS SETOF uuid
    LANGUAGE sql STABLE SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
    SELECT pl.meeting_series_id
      FROM genesis.placement pl
      JOIN genesis.timetable_version v ON v.id = pl.version_id
     WHERE pl.meeting_series_id = ANY (p_series) AND v.status <> 'discarded'
    UNION
    SELECT o.meeting_series_id FROM genesis.session_occurrence o WHERE o.meeting_series_id = ANY (p_series)
    UNION
    SELECT r.meeting_series_id FROM genesis.reconciliation_item r WHERE r.meeting_series_id = ANY (p_series)
$$;

COMMENT ON FUNCTION genesis.meeting_series_in_use(uuid[]) IS
    'The series among the given ones that a live placement, an occurrence or a reconciliation item refers to (D-21).';

-- Whether every live placement of p_series fits the series as it would become (the API asks before it writes).
CREATE FUNCTION genesis.series_placements_fit(
    p_series uuid, p_pattern text, p_parity text, p_fixed_mask bigint, p_duration_minutes integer) RETURNS boolean
    LANGUAGE sql STABLE SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
    SELECT NOT EXISTS (
        SELECT 1
          FROM genesis.placement pl
          JOIN genesis.timetable_version v ON v.id = pl.version_id
          JOIN genesis.meeting_series ms ON ms.id = pl.meeting_series_id
          JOIN genesis.component_section cs ON cs.id = ms.section_id
          JOIN genesis.offering_component oc ON oc.id = cs.component_id
          JOIN genesis.course_offering co ON co.id = oc.offering_id
          JOIN genesis.delivery_period dp ON dp.id = co.delivery_period_id
         WHERE pl.meeting_series_id = p_series
           AND v.status <> 'discarded'
           AND NOT genesis.placement_fits_series(pl.week_mask, pl.duration_minutes, p_pattern, p_parity, p_fixed_mask, p_duration_minutes, dp.week_mask))
$$;

COMMENT ON FUNCTION genesis.series_placements_fit(uuid, text, text, bigint, integer) IS
    'True when every live placement of the series fits the given pattern, parity, mask and length within its period (D-21).';

REVOKE ALL ON FUNCTION genesis.placement_fits_series(bigint, integer, text, text, bigint, integer, bigint) FROM PUBLIC;
REVOKE ALL ON FUNCTION genesis.meeting_series_in_use(uuid[]) FROM PUBLIC;
REVOKE ALL ON FUNCTION genesis.series_placements_fit(uuid, text, text, bigint, integer) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION genesis.placement_fits_series(bigint, integer, text, text, bigint, integer, bigint) TO genesis_api;
GRANT EXECUTE ON FUNCTION genesis.meeting_series_in_use(uuid[]) TO genesis_api;
GRANT EXECUTE ON FUNCTION genesis.series_placements_fit(uuid, text, text, bigint, integer) TO genesis_api;

-- A series that changes its pattern, parity, mask or length keeps only placements that still fit it (WR-A-01); otherwise the
-- regeneration is refused. Retiring or reviving a series is not a change of its weeks.
CREATE FUNCTION genesis.tg_meeting_series_placement_fit() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
BEGIN
    IF NOT genesis.series_placements_fit(NEW.id, NEW.week_pattern, NEW.parity, NEW.fixed_week_mask, NEW.duration_minutes) THEN
        RAISE EXCEPTION 'meeting series %: a placement no longer fits its weeks or its length', NEW.id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'placement_fits_series';
    END IF;
    RETURN NEW;
END $$;

COMMENT ON FUNCTION genesis.tg_meeting_series_placement_fit() IS
    'Refuses a change of a meeting series that a live placement would no longer fit (D-21).';

CREATE TRIGGER meeting_series_placement_fit
    BEFORE UPDATE OF week_pattern, parity, fixed_week_mask, duration_minutes ON genesis.meeting_series
    FOR EACH ROW
    WHEN (OLD.week_pattern IS DISTINCT FROM NEW.week_pattern OR OLD.parity IS DISTINCT FROM NEW.parity
          OR OLD.fixed_week_mask IS DISTINCT FROM NEW.fixed_week_mask OR OLD.duration_minutes IS DISTINCT FROM NEW.duration_minutes)
    EXECUTE FUNCTION genesis.tg_meeting_series_placement_fit();

-- An offering that moves to another delivery period keeps only placements whose weeks lie within the new period (CR-A-01). The
-- new period is locked FOR SHARE first, as course_offering_period_share does, so a concurrent change of its weeks serialises
-- with this check.
CREATE FUNCTION genesis.tg_course_offering_period_placements() RETURNS trigger
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = genesis, pg_temp AS $$
DECLARE
    v_period bigint;
BEGIN
    SELECT p.week_mask INTO v_period FROM genesis.delivery_period p WHERE p.id = NEW.delivery_period_id FOR SHARE;
    IF EXISTS (
        SELECT 1
          FROM genesis.placement pl
          JOIN genesis.timetable_version v ON v.id = pl.version_id
          JOIN genesis.meeting_series ms ON ms.id = pl.meeting_series_id
          JOIN genesis.component_section cs ON cs.id = ms.section_id
          JOIN genesis.offering_component oc ON oc.id = cs.component_id
         WHERE oc.offering_id = NEW.id
           AND v.status <> 'discarded'
           AND (v_period IS NULL OR (pl.week_mask & ~v_period) <> 0)) THEN
        RAISE EXCEPTION 'course offering %: a placement has weeks outside the new delivery period', NEW.id
            USING ERRCODE = 'check_violation', CONSTRAINT = 'placement_mask_in_period';
    END IF;
    RETURN NEW;
END $$;

COMMENT ON FUNCTION genesis.tg_course_offering_period_placements() IS
    'Refuses moving a course offering to a delivery period that a live placement of its series has weeks outside of (D-21).';

CREATE TRIGGER course_offering_period_placements
    BEFORE UPDATE OF delivery_period_id ON genesis.course_offering
    FOR EACH ROW WHEN (OLD.delivery_period_id IS DISTINCT FROM NEW.delivery_period_id)
    EXECUTE FUNCTION genesis.tg_course_offering_period_placements();
