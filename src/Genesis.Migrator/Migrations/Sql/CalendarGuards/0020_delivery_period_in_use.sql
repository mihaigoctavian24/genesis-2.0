-- In-use check of a delivery period (D-21): a period referenced by a course offering cannot be shrunk or deleted.
-- SECURITY INVOKER: the API role reads course_offering through a USING (true) policy. Not granted to genesis_worker.

CREATE FUNCTION genesis.delivery_period_in_use(p_period uuid) RETURNS boolean
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp AS $$
    SELECT EXISTS (
        SELECT 1 FROM genesis.course_offering o WHERE o.delivery_period_id = p_period)
$$;

COMMENT ON FUNCTION genesis.delivery_period_in_use(uuid) IS
    'True when at least one course offering references the delivery period (D-21); a used period cannot shrink or be deleted.';

GRANT EXECUTE ON FUNCTION genesis.delivery_period_in_use(uuid) TO genesis_api;
