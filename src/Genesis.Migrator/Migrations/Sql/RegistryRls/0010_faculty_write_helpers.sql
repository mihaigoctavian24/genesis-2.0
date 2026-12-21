-- Helpers of the faculty write policies on the tables a faculty owns through its programs (D-47, D-55). The faculty of a
-- program is its faculty_id; the faculty of a student group or of a course is the faculty of its program.
--
-- Both run as the caller: reading program and student_group is open to genesis_api, so the helpers see the same rows the
-- caller does and need no elevated rights. PUBLIC holds no EXECUTE (bootstrap's default privileges revoke it); only the
-- API evaluates these policies.

CREATE FUNCTION genesis.program_faculty(p_program uuid) RETURNS uuid
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp
    AS $$
    SELECT faculty_id FROM genesis.program WHERE id = p_program
$$;

CREATE FUNCTION genesis.group_faculty(p_group uuid) RETURNS uuid
    LANGUAGE sql STABLE SECURITY INVOKER SET search_path = genesis, pg_temp
    AS $$
    SELECT p.faculty_id
      FROM genesis.student_group g
      JOIN genesis.program p ON p.id = g.program_id
     WHERE g.id = p_group
$$;

REVOKE ALL ON FUNCTION genesis.program_faculty(uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION genesis.group_faculty(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION genesis.program_faculty(uuid) TO genesis_api;
GRANT EXECUTE ON FUNCTION genesis.group_faculty(uuid) TO genesis_api;
